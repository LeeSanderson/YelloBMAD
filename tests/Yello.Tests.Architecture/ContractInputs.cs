using System.Collections;
using System.Reflection;
using Yello.Contracts;
using Yello.Contracts.Accounts;
using Yello.Contracts.ApiTokens;
using Yello.Contracts.Invitations;
using Yello.Contracts.Labels;
using Yello.Contracts.Lists;
using Yello.Contracts.Memberships;
using Yello.Contracts.Projects;
using Yello.Contracts.Spaces;
using Yello.Contracts.Tasks;
using Yello.Domain.Accounts;
using Yello.Domain.ApiTokens;
using Yello.Domain.Labels;
using Yello.Domain.Memberships;
using Yello.Domain.Projects;
using Yello.Domain.Spaces;
using Yello.Domain.Statuses;
using Yello.Domain.Tasks;

namespace Yello.Tests.Architecture;

/// <summary>
/// The accepted-input part of a snapshot: what each write route's body accepts, the closed vocabularies the API accepts,
/// and the input limits, each read from its source.
/// </summary>
/// <remarks>
/// <para>
/// <b>A body read as a document is described by its reader</b>, not only by its request record: the reader declares the
/// members it reads (<c>AcceptedMembers</c>) and those it requires (<c>RequiredMembers</c>), so a reader that stops
/// reading a member drops it from the snapshot. Each member's JSON type and nullability come from the request record,
/// whose members <c>ContractSnapshotTests</c> holds equal to the reader's. A bound body is its record.
/// </para>
/// <para>
/// <b>Every write route the Host maps is listed here</b>, a body-less one with no members, and the Isolation suite fails a
/// mapped write route this list does not hold. Capacity bounds are not input shape and are not here.
/// </para>
/// </remarks>
internal static class ContractInputs
{
    private const string Delete = "DELETE";

    private const string Patch = "PATCH";

    private const string Post = "POST";

    private const string Put = "PUT";

    /// <summary>
    /// Every write route, with what its body accepts.
    /// </summary>
    /// <returns>The inputs.</returns>
    public static IReadOnlyList<SnapshotInput> Inputs() =>
        [.. Writes().Select(write => new SnapshotInput(write.Method, write.Pattern, MembersOf(write.Record, write.Reader)))];

    /// <summary>
    /// Every contract type a request body reaches inside it, so a member of a nested object is held as the body's own are.
    /// </summary>
    /// <returns>The shapes, by type name.</returns>
    public static IReadOnlyList<SnapshotShape> Shapes()
    {
        var shapes = new Dictionary<string, SnapshotShape>(StringComparer.Ordinal);
        var pending = new Queue<Type>(Writes().Select(write => write.Record).OfType<Type>().SelectMany(record => ContractShapes.MembersOf(record).Reached));

        while (pending.TryDequeue(out var type))
        {
            if (shapes.ContainsKey(ContractShapes.NameOf(type)))
            {
                continue;
            }

            var (members, reached) = ContractShapes.MembersOf(type);

            shapes[ContractShapes.NameOf(type)] = new SnapshotShape(ContractShapes.NameOf(type), members);

            foreach (var next in reached)
            {
                pending.Enqueue(next);
            }
        }

        return [.. shapes.Values];
    }

    /// <summary>
    /// Every closed vocabulary a route accepts.
    /// </summary>
    /// <returns>The vocabularies.</returns>
    public static IReadOnlyList<SnapshotVocabulary> Vocabularies() =>
    [
        new(nameof(ListSorts), [.. typeof(ListSorts).GetProperties(BindingFlags.Public | BindingFlags.Static).Select(property => property.GetValue(null) as string ?? string.Empty)]),
        new(nameof(LabelColours), [.. LabelColours.Keys]),
        new(nameof(AssignableRoles), [.. (Static(typeof(AssignableRoles), "ByCode") as IDictionary)?.Keys.Cast<string>() ?? []]),

        // Not input, but a closed set a client branches on: a problem type dropped breaks every client that reads it.
        new(nameof(ProblemTypes), [.. typeof(ProblemTypes).GetProperties(BindingFlags.Public | BindingFlags.Static).Where(property => property.PropertyType == typeof(string)).Select(property => property.GetValue(null) as string ?? string.Empty)]),
    ];

    /// <summary>
    /// Every request header the API reads and every response header it promises, from the catalogue in the contracts.
    /// </summary>
    /// <returns>The headers.</returns>
    public static IReadOnlyList<SnapshotHeader> Headers() =>
    [
        .. ApiHeaders.Read.Select(name => new SnapshotHeader(name, ContractCompatibility.RequestHeader)),
        .. ApiHeaders.Promised.Select(name => new SnapshotHeader(name, ContractCompatibility.ResponseHeader)),
    ];

    /// <summary>
    /// Every input limit, read from the constant the reader or the value object applies.
    /// </summary>
    /// <returns>The limits.</returns>
    public static IReadOnlyList<SnapshotLimit> Limits() =>
    [
        Limit(typeof(TaskTitle), nameof(TaskTitle.MaxLength)),
        Limit(typeof(SpaceName), nameof(SpaceName.MaxLength)),
        Limit(typeof(ProjectName), nameof(ProjectName.MaxLength)),
        Limit(typeof(LabelName), nameof(LabelName.MaxLength)),
        Limit(typeof(StatusName), nameof(StatusName.MaxLength)),
        Limit(typeof(ApiTokenName), nameof(ApiTokenName.MaxLength)),
        Limit(typeof(EmailAddressRule), nameof(EmailAddressRule.MaxLength)),
        Limit(ApplicationType("Accounts.RegisterAccount.RegisterAccountValidator"), "DisplayNameMaxLength"),
        Limit(ApplicationType("Accounts.RegisterAccount.RegisterAccountValidator"), "PasswordMaxLength"),
        Limit(ApplicationType("Accounts.AuthenticateAccount.AuthenticateAccountValidator"), "EmailAddressMaxLength"),
        Limit(ApplicationType("Accounts.AuthenticateAccount.AuthenticateAccountValidator"), "PasswordMaxLength"),
        Limit(HostType("Endpoints.TaskEditBody"), "MostLabelIds"),
        Limit(HostType("Endpoints.TaskEditBody"), "LongestDueDate"),
        Limit(HostType("Endpoints.TaskDescriptionBody"), "MostChanges"),
        Limit(HostType("Endpoints.TaskDescriptionBody"), "MostBodyBytes"),
        Limit(HostType("Endpoints.ListQueryReading"), "MostFilterIds"),
        Limit(HostType("Endpoints.ListQueryReading"), "LongestDueBound"),
        Limit(HostType("Sync.SyncConnection"), "MostMessageBytes"),
        Limit(ProductionAssemblies.Application.GetType("Yello.Application.Lists.ListCursorText", throwOnError: true)!, "Longest"),
        Limit(ProductionAssemblies.Application.GetType("Yello.Application.Memberships.ListMemberships.MembershipCursorText", throwOnError: true)!, "Longest"),
        Limit(typeof(Idempotency), nameof(Idempotency.MaxKeyLength)),
    ];

    private static IEnumerable<(string Method, string Pattern, Type? Record, string? Reader)> Writes() =>
    [
        (Post, AccountRoutes.Register, typeof(RegisterAccountRequest), null),
        (Delete, AccountRoutes.Account, null, null),
        (Post, SessionRoutes.Authenticate, typeof(SignInRequest), null),
        (Delete, SessionRoutes.Authenticate, null, null),
        (Post, ApiTokenRoutes.Issue, typeof(IssueApiTokenRequest), null),
        (Delete, ApiTokenRoutes.Revoke, null, null),
        (Post, InvitationRoutes.Issue, typeof(IssueInvitationRequest), null),
        (Delete, InvitationRoutes.Invitation, null, null),
        (Post, InvitationRoutes.Acceptance, typeof(AcceptInvitationRequest), null),
        (Post, LabelRoutes.Create, typeof(CreateLabelRequest), null),
        (Delete, LabelRoutes.Label, null, null),
        (Patch, MembershipRoutes.Membership, typeof(ChangeMembershipRoleRequest), null),
        (Delete, MembershipRoutes.Membership, null, null),
        (Delete, MembershipRoutes.Own, null, null),
        (Post, OwnershipOfferRoutes.Offers, typeof(OfferOwnershipRequest), "OwnershipOfferBody"),
        (Delete, OwnershipOfferRoutes.Offer, null, null),
        (Post, OwnershipOfferRoutes.Acceptance, null, null),
        (Post, OwnershipOfferRoutes.Decline, null, null),
        (Post, ProjectRoutes.Create, typeof(CreateProjectRequest), null),
        (Patch, ProjectRoutes.Rename, typeof(RenameProjectRequest), null),
        (Delete, ProjectRoutes.Project, null, null),
        (Post, ProjectStatusRoutes.Collection, typeof(AddProjectStatusRequest), null),
        (Patch, ProjectStatusRoutes.Item, typeof(RenameProjectStatusRequest), null),
        (Post, ProjectStatusRoutes.Place, typeof(PlaceProjectStatusRequest), null),
        (Post, ProjectStatusRoutes.Remove, typeof(RemoveProjectStatusRequest), null),
        (Post, ProjectStatusRoutes.Restore, null, null),
        (Post, ProjectStatusRoutes.TasksToProject, typeof(MoveStatusTasksToProjectRequest), "TaskProjectMoveBody"),
        (Post, SpaceRoutes.Directory, typeof(CreateSpaceRequest), null),
        (Patch, SpaceRoutes.Active, typeof(RenameSpaceRequest), null),
        (Delete, SpaceRoutes.Active, null, null),
        (Post, SpaceRoutes.Statuses, typeof(AddSpaceStatusRequest), null),
        (Patch, SpaceRoutes.Status, typeof(RenameSpaceStatusRequest), null),
        (Post, SpaceRoutes.StatusPlace, typeof(PlaceSpaceStatusRequest), null),
        (Post, SpaceRoutes.StatusRemove, typeof(RemoveSpaceStatusRequest), null),
        (Post, TaskRoutes.Create, typeof(CreateTaskRequest), null),
        (Patch, TaskRoutes.Task, typeof(EditTaskRequest), "TaskEditBody"),
        (Delete, TaskRoutes.Task, null, null),
        (Post, TaskRoutes.Move, typeof(MoveTaskRequest), "TaskMoveBody"),
        (Post, TaskRoutes.ProjectMove, typeof(MoveTaskToProjectRequest), "TaskProjectMoveBody"),
        (Put, TaskRoutes.Assignee, typeof(AssignTaskRequest), "TaskAssigneeEndpoints"),
        (Post, TaskRoutes.DescriptionChanges, typeof(TaskDescriptionChangesRequest), "TaskDescriptionBody"),
    ];

    private static List<SnapshotMember> MembersOf(Type? record, string? reader)
    {
        if (record is null)
        {
            return [];
        }

        var members = ContractShapes.MembersOf(record).Members;

        if (reader is null)
        {
            return [.. members];
        }

        var type = HostType("Endpoints." + reader);
        var accepted = Names(type, "AcceptedMembers");
        var required = Names(type, "RequiredMembers");

        return
        [
            .. accepted.Select(name => (members.FirstOrDefault(member => member.Name == name)
                ?? throw new InvalidOperationException($"{reader} reads {name}, which {record.Name} does not state.")) with { Required = required.Contains(name) }),
        ];
    }

    private static List<string> Names(Type reader, string declaration) =>
        reader.GetProperty(declaration, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static)?.GetValue(null) is IEnumerable<string> names
            ? [.. names]
            : [];

    private static SnapshotLimit Limit(Type type, string member) =>
        new($"{type.Name}.{member}", Convert.ToInt32(Static(type, member), System.Globalization.CultureInfo.InvariantCulture));

    private static object Static(Type type, string member)
    {
        const BindingFlags anyStatic = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;

        return type.GetField(member, anyStatic)?.GetValue(null)
            ?? type.GetProperty(member, anyStatic)?.GetValue(null)
            ?? throw new InvalidOperationException($"{type.Name}.{member} is not a static member.");
    }

    private static Type HostType(string name) =>
        ProductionAssemblies.Host.GetType("Yello.Host." + name, throwOnError: true)!;

    private static Type ApplicationType(string name) =>
        ProductionAssemblies.Application.GetType("Yello.Application." + name, throwOnError: true)!;
}
