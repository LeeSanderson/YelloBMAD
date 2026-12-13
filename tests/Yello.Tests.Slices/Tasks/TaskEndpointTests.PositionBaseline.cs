using System.Net;
using System.Text.Json.Nodes;
using Xunit;
using Yello.Contracts;
using Yello.Contracts.Tasks;
using Yello.Tests.Shared;
using static Yello.Tests.Slices.Tasks.TaskDescriptionSliceWire;
using static Yello.Tests.Slices.Tasks.TaskEditWire;
using static Yello.Tests.Slices.Tasks.TaskWire;

namespace Yello.Tests.Slices.Tasks;

/// <summary>
/// The two Task bodies left out of the position refusal - the assignee and the description change - refuse a position
/// member too, before <c>v1</c>'s accepted input is locked: refusing one later would narrow a published version.
/// </summary>
/// <remarks>
/// <para>
/// <b>Valid bodies, plus the position member.</b> The assignee body unassigns (<c>membershipId: null</c>, which every Task
/// accepts); the description body is a real change made by a replica of the real strategy. So a reader that ignored the
/// member would answer <c>200</c> and write, and only the refusal makes the case pass.
/// </para>
/// <para>
/// <b>Seed constraints:</b> none written here. The Account, Space, Project and Task are made by the product over the wire,
/// so every foreign key (<c>FK_Task_Project</c>, the composite <c>(SpaceId, TaskId)</c> key of
/// <c>TaskDescriptionChange</c>) is the product's to keep.
/// </para>
/// </remarks>
public sealed partial class TaskEndpointTests
{
    /// <summary>
    /// The two bodies, by route, on both surfaces.
    /// </summary>
    public static TheoryData<string, IsolationSurface> RemainingPositionBodies => new()
    {
        { "assignee", IsolationSurface.Session },
        { "assignee", IsolationSurface.ApiToken },
        { "description-changes", IsolationSurface.Session },
        { "description-changes", IsolationSurface.ApiToken },
    };

    /// <summary>
    /// The assignee and description-change bodies refuse a position member in any letter case with
    /// <c>400 invalid-task-edit</c>, on both surfaces, and nothing is written: no Task moves and no description change is
    /// appended.
    /// </summary>
    /// <param name="body">Which body.</param>
    /// <param name="surface">The surface it is sent on.</param>
    /// <returns>A task.</returns>
    [Theory(Skip = "red: AC8 (Q9 a) - the assignee and description-change readers still ignore positionKey and afterTaskId")]
    [MemberData(nameof(RemainingPositionBodies))]
    [Trait("Requirement", "FR-37")]
    [Trait("Requirement", "FR-35")]
    [Trait("Requirement", "AD-15")]
    public async Task A_position_member_in_the_assignee_or_description_body_is_refused_and_writes_nothing(string body, IsolationSurface surface)
    {
        var database = Available();
        Actor? owner = null;
        var taskId = Guid.Empty;
        var answers = new List<(string Member, WireResponse Answer)>();
        IReadOnlyList<TaskRow>? before = null;
        IReadOnlyList<TaskRow>? after = null;
        var changesBefore = -1;
        var changesAfter = -1;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            owner = await RegisterAsync(client, database);
            var token = await IssueTokenAsync(owner, owner.SpaceId);

            (_, taskId) = await ProjectWithTaskAsync(owner, "Not to be placed");

            before = await TaskRowsAsync(database, owner.SpaceId);
            changesBefore = (await RowsAsync(database, owner.SpaceId, taskId)).Count;

            foreach (var member in PositionMembers)
            {
                // An afterTaskId names the Task itself, a real id of the Space, so a reader that honoured it would act on it.
                JsonNode value = member.StartsWith('a') || member.StartsWith('A') ? JsonValue.Create(taskId.ToString("D")) : JsonValue.Create("a0");

                answers.Add((member, await SendWithPositionAsync(body, surface, owner, token, taskId, member, value)));
            }

            after = await TaskRowsAsync(database, owner.SpaceId);
            changesAfter = (await RowsAsync(database, owner.SpaceId, taskId)).Count;
        });

        Assert.NotNull(before);
        Assert.Equal(PositionMembers.Length, answers.Count);
        Assert.All(answers, sent =>
        {
            Assert.True(sent.Answer.StatusCode == HttpStatusCode.BadRequest, $"{body} {sent.Member}: {sent.Answer.StatusCode} {sent.Answer.Body}");
            Assert.Equal(ProblemTypes.InvalidTaskEdit, Problem(sent.Answer)?.Type);
        });

        Assert.Equal(
            before.Select(row => (row.Id, row.ProjectId, row.StatusId, row.PositionKey)).Order(),
            after!.Select(row => (row.Id, row.ProjectId, row.StatusId, row.PositionKey)).Order());
        Assert.Equal(changesBefore, changesAfter);
    }

    private static async Task<WireResponse> SendWithPositionAsync(string body, IsolationSurface surface, Actor owner, string token, Guid taskId, string member, JsonNode value)
    {
        JsonObject content;

        if (body == "assignee")
        {
            content = new JsonObject { ["membershipId"] = null };
        }
        else
        {
            var editor = NewEditor();
            var batch = await BatchOf(editor, editor.Insert(0, "placed")).ReadAsStringAsync(TestContext.Current.CancellationToken);

            content = JsonNode.Parse(batch)?.AsObject() ?? throw new InvalidOperationException("The batch is not a JSON object.");
        }

        content[member] = value;

        var raw = RawBody(content.ToJsonString());

        return body switch
        {
            "assignee" when surface == IsolationSurface.ApiToken =>
                await owner.Session.SendWithTokenAndHeadersAsync(HttpMethod.Put, TaskRoutes.AssigneeOf(owner.SpaceId, taskId), token, raw, NoHeaders),
            "assignee" =>
                await owner.Session.SendWithHeadersAsync(HttpMethod.Put, TaskRoutes.AssigneeOf(owner.SpaceId, taskId), raw, NoHeaders),
            "description-changes" => await SendChangesOnAsync(surface, owner, token, taskId, raw),
            _ => throw new ArgumentOutOfRangeException(nameof(body), body, "Not a body this case sends."),
        };
    }
}
