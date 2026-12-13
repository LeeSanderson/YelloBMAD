using System.Net;
using System.Text.Json;
using Xunit;
using Yello.Contracts;
using Yello.Contracts.Boards;
using Yello.Contracts.Lists;
using Yello.Contracts.Tasks;
using Yello.Tests.Shared;
using static Yello.Tests.Slices.Tasks.ProjectMoveSliceWire;
using static Yello.Tests.Slices.Tasks.StatusBulkMoveSliceWire;
using static Yello.Tests.Slices.Tasks.TaskEditWire;
using static Yello.Tests.Slices.Tasks.TaskWire;
using RemovalWire = Yello.Tests.Slices.Projects.StatusRemovalWire;

namespace Yello.Tests.Slices.Tasks;

/// <summary>
/// A Task's position over the API: readable on every Token read in the Session's order, and refused - never ignored - on
/// every Token-reachable body that names a Task. And an unhandled failure answered as a problem on both surfaces.
/// </summary>
/// <remarks>
/// <para>
/// <b>Placement the server assigns is not a write.</b> A Status change, a project move and a bulk move all append to the end
/// of the destination column; the caller cannot choose where. Only a member that names a position is refused.
/// </para>
/// <para>
/// <b>Whole member names, any letter case.</b> A position member is <c>positionKey</c> or <c>afterTaskId</c>; a member that
/// merely contains "position" is not one, so a Status's own <c>position</c> on the Status routes is untouched.
/// </para>
/// </remarks>
public sealed partial class TaskEndpointTests
{
    private const string PositionRefusalRed =
        "red: AC5 - the Task create, edit, project-move and bulk-move bodies ignore a position member today instead of refusing it";

    private const string UnexpectedFailureRed =
        "red: AC7 - an unhandled exception answers 500 with no body today; there is no exception handler or problem type for it";

    // Stand-in for ProblemTypes.UnexpectedFailure, which does not exist yet: replace the literal with the property when
    // the type is added, so the case reads the contract and not its own copy.
    private const string UnexpectedFailureType = "urn:yello:problem:unexpected-failure";

    private static readonly string[] PositionMembers = ["positionKey", "PositionKey", "POSITIONKEY", "afterTaskId", "AfterTaskID"];

    /// <summary>
    /// The four Token-reachable bodies that name a Task, by route.
    /// </summary>
    public static TheoryData<string, IsolationSurface> PositionBodies => new()
    {
        { "create", IsolationSurface.Session },
        { "create", IsolationSurface.ApiToken },
        { "edit", IsolationSurface.Session },
        { "edit", IsolationSurface.ApiToken },
        { "project-move", IsolationSurface.Session },
        { "project-move", IsolationSurface.ApiToken },
        { "bulk-move", IsolationSurface.Session },
        { "bulk-move", IsolationSurface.ApiToken },
    };

    /// <summary>
    /// A Token reads every Task's position key on the Board, each column page, the List View and the Task itself, and in
    /// Board order gets the ids of each column in exactly the Session's order: a script can reproduce what a person sees.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "FR-35")]
    [Trait("Requirement", "C-5")]
    [Trait("Requirement", "AD-15")]
    [Trait("Requirement", "AD-4")]
    public async Task A_Token_reads_each_position_and_each_column_in_the_order_the_Session_reads()
    {
        var database = Available();
        Actor? owner = null;
        var secondStatusId = Guid.Empty;
        var reads = new Dictionary<IsolationSurface, List<string>>();

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            owner = await RegisterAsync(client, database);
            var token = await IssueTokenAsync(owner, owner.SpaceId);
            var projectId = await CreateProjectAsync(owner, "Ordering over the API");
            var statuses = await StatusesAsync(database, owner.SpaceId);

            secondStatusId = statuses[1].Id;

            foreach (var title in CreationOrderTitles)
            {
                _ = IdOf(await CreateTaskAsync(owner, owner.SpaceId, projectId, title));
            }

            // One Task changes Status, so two columns hold Tasks and the order is per column, not one list.
            var moved = (await TaskRowsAsync(database, owner.SpaceId))[0].Id;

            Assert.Equal(HttpStatusCode.OK, (await EditTaskAsync(owner, owner.SpaceId, moved, Body(new { statusId = statuses[1].Id }))).StatusCode);

            foreach (var surface in new[] { IsolationSurface.Session, IsolationSurface.ApiToken })
            {
                reads[surface] = await OrderedReadsAsync(surface, owner, token, projectId, statuses.Select(status => status.Id).ToList());
            }
        });

        Assert.NotNull(owner);

        // Anchor: the Session's reads carry every Task with a key, in two columns, so equality below is about order.
        Assert.Contains(reads[IsolationSurface.Session], line => line.StartsWith($"board {secondStatusId:D}: ", StringComparison.Ordinal) && line.Length > 80);
        Assert.DoesNotContain(reads[IsolationSurface.Session], line => line.Contains("no-key", StringComparison.Ordinal));
        Assert.Equal(reads[IsolationSurface.Session], reads[IsolationSurface.ApiToken]);
    }

    /// <summary>
    /// Every Token-reachable body that names a Task refuses a position member in any letter case with
    /// <c>400 invalid-task-edit</c>, on both surfaces alike, and no Task's position key, Project or count changes.
    /// </summary>
    /// <param name="body">Which body.</param>
    /// <param name="surface">The surface it is sent on.</param>
    /// <returns>A task.</returns>
    [Theory(Skip = PositionRefusalRed)]
    [MemberData(nameof(PositionBodies))]
    [Trait("Requirement", "FR-35")]
    [Trait("Requirement", "C-5")]
    [Trait("Requirement", "AD-15")]
    public async Task A_position_member_in_a_Task_body_is_refused_and_moves_nothing(string body, IsolationSurface surface)
    {
        var database = Available();
        Actor? owner = null;
        var answers = new List<(string Member, WireResponse Answer)>();
        IReadOnlyList<TaskRow>? before = null;
        IReadOnlyList<TaskRow>? after = null;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            owner = await RegisterAsync(client, database);
            var token = await IssueTokenAsync(owner, owner.SpaceId);
            var projects = await TwoProjectsAsync(owner, ["First", "Second"], ["Elsewhere"]);
            var statuses = await StatusesAsync(database, owner.SpaceId);

            before = await TaskRowsAsync(database, owner.SpaceId);

            foreach (var member in PositionMembers)
            {
                // An afterTaskId names a real Task of the same Project, so a reader that honoured it would really place.
                object value = "a0";

                if (member.StartsWith('a') || member.StartsWith('A'))
                {
                    value = projects.InSource[1];
                }

                var sent = await SendPositionBodyAsync(new PositionBody(body, surface, owner, token, projects, statuses[0].Id), (member, value));

                answers.Add((member, sent));
            }

            after = await TaskRowsAsync(database, owner.SpaceId);
        });

        Assert.NotNull(before);
        Assert.Equal(PositionMembers.Length, answers.Count);
        Assert.All(answers, sent =>
        {
            Assert.True(sent.Answer.StatusCode == HttpStatusCode.BadRequest, $"{body} {sent.Member}: {sent.Answer.StatusCode} {sent.Answer.Body}");
            Assert.Equal(ProblemTypes.InvalidTaskEdit, Problem(sent.Answer)?.Type);
        });

        // Nothing written: the same Tasks, each with its key and Project, and no Task created.
        Assert.Equal(
            before.Select(row => (row.Id, row.ProjectId, row.StatusId, row.PositionKey)).Order(),
            after!.Select(row => (row.Id, row.ProjectId, row.StatusId, row.PositionKey)).Order());
    }

    /// <summary>
    /// An exception nothing handles, forced on a Space-scoped write, answers both surfaces <c>500</c> as
    /// <c>application/problem+json</c> with the unexpected-failure type and one fixed detail, carrying no exception message,
    /// stack, Space, Task title or id; the Host's log still records the exception.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = UnexpectedFailureRed)]
    [Trait("Requirement", "NFR-5")]
    [Trait("Requirement", "AR-34")]
    [Trait("Requirement", "AD-4")]
    [Trait("Priority", "P1")]
    public async Task An_unhandled_failure_answers_both_surfaces_a_content_free_problem_and_is_still_logged()
    {
        var database = Available();
        Actor? owner = null;
        var taskId = Guid.Empty;
        var answers = new Dictionary<IsolationSurface, WireResponse>();
        const string title = "Kestrel quarterly secret";

        var log = await HostProcess.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            owner = await RegisterAsync(client, database);
            var token = await IssueTokenAsync(owner, owner.SpaceId);

            (_, taskId) = await ProjectWithTaskAsync(owner, title);

            var trigger = await PlantFailingTaskUpdateTriggerAsync(database, taskId);

            try
            {
                foreach (var surface in new[] { IsolationSurface.Session, IsolationSurface.ApiToken })
                {
                    answers[surface] = await EditTaskOnAsync(surface, owner, token, taskId, Body(new { title = "Renamed" }));
                }
            }
            finally
            {
                await RemovalWire.DropTriggerAsync(database, trigger);
            }
        });

        Assert.NotNull(owner);

        foreach (var (surface, answer) in answers)
        {
            Assert.True(answer.StatusCode == HttpStatusCode.InternalServerError, $"{surface}: {answer.StatusCode} {answer.Body}");
            Assert.StartsWith("application/problem+json", answer.ContentType ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(UnexpectedFailureType, Problem(answer)?.Type);

            foreach (var secret in new[] { "Forced failure", title, owner.SpaceId.ToString("D"), taskId.ToString("D"), "   at ", "Exception" })
            {
                Assert.DoesNotContain(secret, answer.Body, StringComparison.OrdinalIgnoreCase);
            }
        }

        // One fixed detail: the two surfaces' bodies differ at most by their trace id.
        Assert.Equal(DetailOf(answers[IsolationSurface.Session]), DetailOf(answers[IsolationSurface.ApiToken]));
        Assert.False(string.IsNullOrWhiteSpace(DetailOf(answers[IsolationSurface.Session])));

        // The failure is not swallowed: the Host still logged it, once per request.
        Assert.Equal(2, CountOf(log, "Forced failure after the Task row write."));
        Assert.DoesNotContain(title, log, StringComparison.Ordinal);
    }

    private static async Task<WireResponse> SendPositionBodyAsync(PositionBody target, (string Name, object Value) position)
    {
        var (body, surface, owner, token, projects, firstStatusId) = target;
        var task = projects.InSource[0];

        return body switch
        {
            "create" => surface == IsolationSurface.ApiToken
                ? await owner.Session.SendWithTokenAndHeadersAsync(HttpMethod.Post, TaskRoutes.CreateIn(owner.SpaceId, projects.SourceId), token, Raw(("title", "Placed"), position), NoHeaders)
                : await owner.Session.SendWithHeadersAsync(HttpMethod.Post, TaskRoutes.CreateIn(owner.SpaceId, projects.SourceId), Raw(("title", "Placed"), position), NoHeaders),
            "edit" => await EditTaskOnAsync(surface, owner, token, task, Raw(("title", "Re-placed"), position)),
            "project-move" => await MoveToProjectOnAsync(surface, owner, token, task, Raw(("projectId", projects.DestinationId), position)),
            "bulk-move" => await BulkMoveOnAsync(surface, owner, token, projects.SourceId, firstStatusId, Raw(("projectId", projects.DestinationId), position)),
            _ => throw new ArgumentOutOfRangeException(nameof(target), body, "Not a Task body this case sends."),
        };
    }

    // Written member by member, so each member name's letter case reaches the Host exactly as the case spells it.
    private static StringContent Raw(params (string Name, object Value)[] members) =>
        RawBody(JsonSerializer.Serialize(members.ToDictionary(member => member.Name, member => member.Value, StringComparer.Ordinal), JsonOptions));

    private static async Task<List<string>> OrderedReadsAsync(IsolationSurface surface, Actor owner, string token, Guid projectId, IReadOnlyList<Guid> statusIds)
    {
        var lines = new List<string>();
        var board = await ReadOnAsync(surface, owner, token, BoardRoutes.BoardOf(owner.SpaceId, projectId));

        using (var document = JsonDocument.Parse(board.Body))
        {
            lines.AddRange(document.RootElement.GetProperty("columns").EnumerateArray().Select(column => $"board {column.GetProperty("statusId").GetGuid():D}: {Ids(column.GetProperty("tasks"))}"));
        }

        foreach (var statusId in statusIds)
        {
            var page = await ReadOnAsync(surface, owner, token, BoardRoutes.ColumnOf(owner.SpaceId, projectId, statusId));

            using var document = JsonDocument.Parse(page.Body);
            lines.Add($"column {statusId:D}: {Ids(document.RootElement.GetProperty("tasks"))}");
        }

        var list = await ReadOnAsync(surface, owner, token, ListRoutes.ListOf(owner.SpaceId, projectId, new ListQuery(ListSorts.Status, [], [], null, null, false)));

        using (var document = JsonDocument.Parse(list.Body))
        {
            lines.Add($"list: {Ids(document.RootElement.GetProperty("tasks"))}");
        }

        return lines;
    }

    private static async Task<WireResponse> ReadOnAsync(IsolationSurface surface, Actor owner, string token, string path)
    {
        var answer = surface == IsolationSurface.ApiToken ? await owner.Session.GetWithTokenAsync(path, token) : await owner.Session.GetAsync(path);

        Assert.True(answer.StatusCode == HttpStatusCode.OK, $"{surface} {path}: {answer.StatusCode} {answer.Body}");

        return answer;
    }

    private static string Ids(JsonElement tasks) =>
        string.Join(",", tasks.EnumerateArray().Select(task =>
            $"{task.GetProperty("id").GetGuid():D}/{(task.TryGetProperty("positionKey", out var key) && key.GetString() is { Length: > 0 } value ? value : "no-key")}"));

    private static string? DetailOf(WireResponse answer)
    {
        using var document = JsonDocument.Parse(answer.Body);

        return document.RootElement.TryGetProperty("detail", out var detail) ? detail.GetString() : null;
    }

    private static int CountOf(string text, string value)
    {
        var count = 0;

        for (var at = text.IndexOf(value, StringComparison.Ordinal); at >= 0; at = text.IndexOf(value, at + value.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    /// <summary>
    /// Where a position body goes: the route, the surface, and the Space's Projects, Tasks and first Status.
    /// </summary>
    private sealed record PositionBody(string Body, IsolationSurface Surface, Actor Owner, string Token, TwoProjects Projects, Guid FirstStatusId);
}
