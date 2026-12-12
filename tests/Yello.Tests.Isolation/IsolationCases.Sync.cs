using System.Net;
using Yello.Contracts;
using Yello.Contracts.Sync;
using Yello.Contracts.Tasks;
using Yello.Tests.Shared;

namespace Yello.Tests.Isolation;

/// <summary>
/// The sync channel's own route, on all three surfaces. Its upgrade for another Space is the boundary <c>404</c>, recorded;
/// from another origin it is refused before any Space is read; a plain request on it is <c>400</c> whatever Space it names,
/// recording nothing; and a Token never reaches it. A write over the channel is served and its log holds no secret.
/// </summary>
/// <remarks>
/// The frames that reach Space data are held on the rows of the requests they are equivalent to: the frame catalogue maps
/// <c>join</c> and <c>changes</c> to the description routes (<c>IsolationCases.TaskDescription.cs</c>) and <c>present</c> to
/// the Task's read, so those rows run a real socket.
/// </remarks>
internal static partial class IsolationCases
{
    private static IEnumerable<IsolationCase> SyncChannelCases() =>
    [
        new IsolationCase(
            "ISO-SYNC-UPGRADE-FOREIGN-SPACE", "I-1, I-2, AD-3", IsolationVector.DirectIdentifier, HttpMethod.Get, SyncRoutes.Sync,
            world => ForeignAsync(world, SyncRoutes.SyncOf),
            new Dictionary<IsolationSurface, Expectation>
            {
                [IsolationSurface.Session] = new SameAsAnchor(HttpStatusCode.BadRequest, ExpectedType: ProblemTypes.SyncUpgradeRequired),
                [IsolationSurface.ApiToken] = new NoCredential(),
                [IsolationSurface.Sync] = new SyncUpgradeNotFound(),
            }),

        new IsolationCase(
            "ISO-SYNC-UPGRADE-FOREIGN-ORIGIN", "I-13, AD-3, AD-7", IsolationVector.DeepLink, HttpMethod.Get, SyncRoutes.Sync,
            world => Task.FromResult(new CaseRequest(
                world.A,
                HttpMethod.Get,
                [new(SyncRoutes.SyncOf(world.A.SpaceId), SyncRoutes.SyncOf(Guid.NewGuid()))],
                TargetSpaceId: null)),
            new Dictionary<IsolationSurface, Expectation>
            {
                [IsolationSurface.Session] = new SameAsAnchor(HttpStatusCode.BadRequest, ExpectedType: ProblemTypes.SyncUpgradeRequired),
                [IsolationSurface.ApiToken] = new NoCredential(),
                [IsolationSurface.Sync] = new SyncOriginRefused(),
            }),

        // A write to the actor's own Task on each surface, so the log check (I-17) runs over a channel that joined and sent:
        // the inserted text is a secret, and no line may carry it.
        new IsolationCase(
            "ISO-SYNC-WRITES-OWN-TASK", "I-17, NFR-6", IsolationVector.Api, HttpMethod.Post, TaskDescriptionWire.ChangesRoute,
            async world =>
            {
                var writer = await world.NewActorAsync("Sw");
                var (_, taskId) = await SeedProjectWithTaskAsync(writer);
                var path = TaskDescriptionWire.ChangesOf(writer.SpaceId, taskId);

                HoldsTheDescription(writer);

                return new CaseRequest(writer, HttpMethod.Post, [new(path, path)], TargetSpaceId: null, Body: OneInsert);
            },
            Http(new Served(HttpStatusCode.OK, (_, _, _) => Task.CompletedTask, "200, the change admitted"), new SyncFrameServed(SyncFrameTypes.Changes))),

        // Presence: present is equivalent to the Task's own read, so its foreign-Task attempts are that route's rows. Each is
        // refused as a Task that exists nowhere, and no presence frame naming the Task reaches the actor's Space or the
        // Task's own.
        new IsolationCase(
            "ISO-SYNC-PRESENT-FOREIGN-SPACE", "I-1, I-16, FR-32", IsolationVector.DirectIdentifier, HttpMethod.Get, TaskRoutes.Task,
            async world =>
            {
                var foreign = await world.NewActorAsync("Pf");
                var (_, taskId) = await SeedProjectWithTaskAsync(foreign);

                return new CaseRequest(
                    world.A,
                    HttpMethod.Get,
                    [new(TaskRoutes.TaskOf(foreign.SpaceId, taskId), TaskRoutes.TaskOf(Guid.NewGuid(), taskId))],
                    foreign.SpaceId,
                    Other: foreign);
            },
            Http(new BoundaryNotFound(), new SyncFrameRefused(SyncFrameTypes.Present, ProblemTypes.NotAvailable))),

        new IsolationCase(
            "ISO-SYNC-PRESENT-FOREIGN-TASK-IN-OWN-SPACE", "I-1, I-4, I-16, FR-32", IsolationVector.DeepLink, HttpMethod.Get, TaskRoutes.Task,
            async world =>
            {
                var own = await world.NewActorAsync("Pu");
                var foreign = await world.NewActorAsync("Px");
                var (_, foreignTask) = await SeedProjectWithTaskAsync(foreign);

                _ = await SeedProjectWithTaskAsync(own);

                return new CaseRequest(
                    own,
                    HttpMethod.Get,
                    [new(TaskRoutes.TaskOf(own.SpaceId, foreignTask), TaskRoutes.TaskOf(own.SpaceId, Guid.NewGuid()))],
                    TargetSpaceId: null,
                    Other: foreign);
            },
            Http(new SameAsAnchor(HttpStatusCode.NotFound, ExpectedType: ProblemTypes.NotAvailable), new SyncFrameRefused(SyncFrameTypes.Present, ProblemTypes.NotAvailable))),

        // tasks-changed: a Board-visible write in one Space of an Account that holds two. The write is served on both HTTP
        // surfaces; on the channel, the Space it was made in hears its id and the other Space of the same Account hears
        // nothing of it.
        new IsolationCase(
            "ISO-SYNC-TASKS-CHANGED-OWN-OTHER-SPACE", "I-2, I-16, UX-DR38", IsolationVector.Write, HttpMethod.Patch, TaskRoutes.Task,
            async world =>
            {
                var (first, second) = await world.OwnerOfTwoAsync("Tc");
                var path = TaskRoutes.TaskOf(first.SpaceId, first.TaskIds[0]);

                return new CaseRequest(first.Actor, HttpMethod.Patch, [new(path, path)], TargetSpaceId: null, Other: second.Actor);
            },
            Http(new Served(HttpStatusCode.OK, (_, _, _) => Task.CompletedTask, "200, the Task edited in its own Space"), new TasksChangedStaysInItsSpace()),
            PendingUntil: "7.6",
            PendingReason: "Nothing publishes tasks-changed until story 7.6 adds the post-commit Task-change fan-out."),
    ];
}
