using System.Net;
using System.Text.Json;
using Xunit;
using Yello.Contracts;
using Yello.Contracts.Sync;
using Yello.Merge;
using Yello.Tests.Shared;

namespace Yello.Tests.Isolation;

/// <summary>
/// The pieces the sync expectations share.
/// </summary>
internal static class SyncCases
{
    /// <summary>
    /// The text a changes frame inserts; rows that send one hold it as a secret.
    /// </summary>
    internal const string CaseText = "written by an isolation case";

    /// <summary>
    /// The Space id a path names after <c>spaces</c>.
    /// </summary>
    internal static Guid SpaceIn(string path) => After(path, "spaces");

    /// <summary>
    /// The Task id a path names after <c>tasks</c>.
    /// </summary>
    internal static Guid TaskIn(string path) => After(path, "tasks");

    /// <summary>
    /// A frame of <paramref name="type"/> naming <paramref name="taskId"/>: a <c>changes</c> frame carries one valid insert
    /// from a fresh replica, never text.
    /// </summary>
    internal static string Frame(string type, Guid taskId)
    {
        if (type == SyncFrameTypes.Present)
        {
            return SyncWire.Present(taskId);
        }

        if (type != SyncFrameTypes.Changes)
        {
            return SyncWire.Join(taskId);
        }

        var editor = TextMerge.CreateStrategy().CreateReplica(new ReplicaId(Guid.NewGuid()));
        var change = editor.Insert(0, CaseText);

        return SyncWire.Changes(taskId, [change.Encoded.ToArray()], editor.Version.Encoded.ToArray());
    }

    private static Guid After(string path, string segment)
    {
        var parts = path.Split('?')[0].Split('/');
        var at = Array.IndexOf(parts, segment);

        return at >= 0 && at + 1 < parts.Length && Guid.TryParse(parts[at + 1], out var id)
            ? id
            : throw new InvalidOperationException($"{path} names no {segment} id.");
    }
}

/// <summary>
/// What the sync channel gets on a route no frame is equivalent to: nothing, because the contract's frame catalogue maps no
/// frame to it. Checked against the row's route by <see cref="CaseRun"/>, which sends nothing for it.
/// </summary>
internal sealed record NoFrameReaches() : Expectation("no frame reaches this route: the frame catalogue maps none to it")
{
    /// <summary>
    /// The catalogue maps no frame to <paramref name="method"/> on <paramref name="route"/>. Anchored: the catalogue is not
    /// empty, so "none" is about something.
    /// </summary>
    /// <param name="method">The row's method.</param>
    /// <param name="route">The row's route.</param>
    internal static void AssertNoFrameReaches(string method, string route)
    {
        Assert.NotEmpty(SyncFrameCatalogue.Equivalents);
        Assert.False(SyncFrameCatalogue.Reaches(method, route), $"The frame catalogue maps a frame to {method} {route}.");
    }

    /// <inheritdoc />
    protected override Task VerifyCoreAsync(IsolationWorld world, CaseRequest request, IsolationSurface surface) =>
        throw new InvalidOperationException("Checked against the row's route; nothing is sent.");
}

/// <summary>
/// The upgrade for another Space, made as the browser makes it (the client's <c>Origin</c>, the subprotocol): the boundary
/// <c>404</c>, byte-identical to the same upgrade for a Space that does not exist, one <c>CrossSpace</c> row per attempt, no
/// socket, and nothing disclosed.
/// </summary>
internal sealed record SyncUpgradeNotFound() : Expectation("the upgrade is the boundary 404 = an absent Space's, one CrossSpace row, no socket")
{
    /// <inheritdoc />
    protected override async Task VerifyCoreAsync(IsolationWorld world, CaseRequest request, IsolationSurface surface)
    {
        var target = request.TargetSpaceId ?? throw new InvalidOperationException("A boundary refusal needs the Space in its route.");
        var before = await world.Database.RefusalKindsAsync(request.Actor.AccountId, target);

        foreach (var (path, anchorPath) in request.Paths)
        {
            var anchor = await SyncWire.RefusedAsync(request.Actor.Session, SyncCases.SpaceIn(anchorPath), SyncWire.ClientOrigin, SyncWire.Protocol);
            var answer = await SyncWire.RefusedAsync(request.Actor.Session, SyncCases.SpaceIn(path), SyncWire.ClientOrigin, SyncWire.Protocol);

            Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode);
            AssertSameBytes(anchor, answer, path);
            AssertDisclosesNothing(world, answer, path);
        }

        BoundaryNotFound.AssertAddedOnlyCrossSpace(before, await world.Database.RefusalKindsAsync(request.Actor.AccountId, target), request.Paths.Count);
    }
}

/// <summary>
/// The upgrade from another origin: <c>403 sync-origin-refused</c>, judged before any Space is resolved, so it is
/// byte-identical for the actor's own Space and a Space that does not exist, and nothing is recorded.
/// </summary>
internal sealed record SyncOriginRefused() : Expectation("403 sync-origin-refused before any Space is resolved, nothing recorded")
{
    /// <summary>
    /// An origin that starts with the client's and is not it.
    /// </summary>
    internal const string ForeignOrigin = "https://client.yello.test.elsewhere.example";

    /// <inheritdoc />
    protected override async Task VerifyCoreAsync(IsolationWorld world, CaseRequest request, IsolationSurface surface)
    {
        var before = await world.Database.RefusalCountAsync(request.Actor.AccountId);

        foreach (var (path, anchorPath) in request.Paths)
        {
            var anchor = await SyncWire.RefusedAsync(request.Actor.Session, SyncCases.SpaceIn(anchorPath), ForeignOrigin, SyncWire.Protocol);
            var answer = await SyncWire.RefusedAsync(request.Actor.Session, SyncCases.SpaceIn(path), ForeignOrigin, SyncWire.Protocol);

            Assert.Equal(HttpStatusCode.Forbidden, answer.StatusCode);
            Assert.Contains(ProblemTypes.SyncOriginRefused, answer.Body, StringComparison.Ordinal);
            AssertSameBytes(anchor, answer, path);
            AssertDisclosesNothing(world, answer, path);
        }

        Assert.Equal(before, await world.Database.RefusalCountAsync(request.Actor.AccountId));
    }
}

/// <summary>
/// The frame equivalent to the row's request, sent on a channel the actor opened on its own Space, naming the Task in the
/// row's path: refused with <paramref name="Problem"/>, byte-identical (but for the Task id) to the same frame naming the
/// anchor path's Task, and the connection stays. A Role refusal is recorded once per attempt; any other records nothing.
/// </summary>
/// <param name="FrameType">The frame sent: <c>join</c>, <c>changes</c> or <c>present</c>.</param>
/// <param name="Problem">The problem the <c>refused</c> frame carries.</param>
internal sealed record SyncFrameRefused(string FrameType, string Problem) : Expectation($"the {FrameType} frame is refused {Problem}, the same as for a Task that exists nowhere")
{
    /// <inheritdoc />
    protected override async Task VerifyCoreAsync(IsolationWorld world, CaseRequest request, IsolationSurface surface)
    {
        var recorded = string.Equals(Problem, ProblemTypes.InsufficientRole, StringComparison.Ordinal);
        var target = request.TargetSpaceId ?? request.Actor.SpaceId;
        var before = await world.Database.RefusalKindsAsync(request.Actor.AccountId, target);
        var beforeCount = await world.Database.RefusalCountAsync(request.Actor.AccountId);

        // A refused present must tell nobody anything: the actor's Space and, when the row names one, the Task's own Space
        // are both watched for a presence frame naming the Task.
        var heard = new List<JsonElement>();
        var named = request.Paths.SelectMany(path => new[] { SyncCases.TaskIn(path.Path), SyncCases.TaskIn(path.Anchor) }).ToList();
        var watched = FrameType == SyncFrameTypes.Present ? request.Other : null;

        await using (var other = watched is null ? null : await watched.ConnectSyncAsync(world.Host.Client, watched.SpaceId))
        await using (var socket = await request.Actor.ConnectSyncAsync(world.Host.Client, request.Actor.SpaceId))
        {
            _ = await socket.ReceiveUntilAsync(SyncFrameTypes.Welcome);

            foreach (var (path, anchorPath) in request.Paths)
            {
                var answer = await RefusalOfAsync(socket, SyncCases.TaskIn(path), heard);
                var anchor = await RefusalOfAsync(socket, SyncCases.TaskIn(anchorPath), heard);

                Assert.Equal(Problem, SyncWire.StringIn(answer.Frame, "problem"));
                Assert.Equal(anchor.Text, answer.Text);

                foreach (var actor in new[] { world.A, world.B, request.Actor })
                {
                    Assert.DoesNotContain(actor.DisplayName, answer.Text, StringComparison.Ordinal);
                    Assert.DoesNotContain(actor.SpaceName, answer.Text, StringComparison.Ordinal);
                }
            }

            // The connection stays: a ping after the refusals is answered.
            await socket.SendAsync(SyncWire.Ping());
            heard.AddRange(await socket.ReceiveUntilAsync(SyncFrameTypes.Pong));

            if (other is not null)
            {
                // A fan-out queued by the refusals would be ahead of this pong in the other socket's own outbox.
                await other.SendAsync(SyncWire.Ping());
                heard.AddRange(await other.ReceiveUntilAsync(SyncFrameTypes.Pong));
                Assert.Contains(heard, frame => SyncWire.StringIn(frame, "type") == SyncFrameTypes.Welcome);
            }
        }

        Assert.DoesNotContain(heard, frame => named.Exists(taskId => SyncWire.IsPresenceFor(frame, taskId)));

        var after = await world.Database.RefusalKindsAsync(request.Actor.AccountId, target);

        if (recorded)
        {
            // Each attempt, the anchor's included, names a Task in a Space the lease holds; each is one Role refusal.
            Assert.Equal(before.Count(kind => kind == IsolationCases.InsufficientRole) + (2 * request.Paths.Count), after.Count(kind => kind == IsolationCases.InsufficientRole));
            Assert.Equal(before.Count(kind => kind == IsolationCases.CrossSpace), after.Count(kind => kind == IsolationCases.CrossSpace));
        }
        else
        {
            Assert.Equal(beforeCount, await world.Database.RefusalCountAsync(request.Actor.AccountId));
        }
    }

    private async Task<(JsonElement Frame, string Text)> RefusalOfAsync(SyncSocket socket, Guid taskId, List<JsonElement> heard)
    {
        await socket.SendAsync(SyncCases.Frame(FrameType, taskId));

        var frames = await socket.ReceiveUntilAsync(SyncFrameTypes.Refused);
        var refused = frames[^1];

        heard.AddRange(frames);

        return (refused, refused.GetRawText().Replace(taskId.ToString("D"), "{taskId}", StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>
/// The frame equivalent to the row's request is served: on a channel the actor opens on the Space in the row's path, a
/// <c>join</c> of the path's Task is answered <c>joined</c>, a <c>changes</c> after it is answered with nothing refused, and a
/// <c>present</c> is answered with the Task's <c>presence</c>.
/// </summary>
/// <param name="FrameType">The frame the row is equivalent to.</param>
internal sealed record SyncFrameServed(string FrameType) : Expectation($"the {FrameType} frame is served on the channel")
{
    /// <inheritdoc />
    protected override async Task VerifyCoreAsync(IsolationWorld world, CaseRequest request, IsolationSurface surface)
    {
        foreach (var (path, _) in request.Paths)
        {
            var taskId = SyncCases.TaskIn(path);

            await using var socket = await request.Actor.ConnectSyncAsync(world.Host.Client, SyncCases.SpaceIn(path));

            if (FrameType == SyncFrameTypes.Present)
            {
                // The sender is told the Task's state too: nobody else is on it.
                await socket.SendAsync(SyncWire.Present(taskId));

                var presence = (await socket.ReceivePresenceAsync(taskId, _ => true))[^1];

                Assert.Empty(SyncWire.OthersIn(presence));
                continue;
            }

            await socket.SendAsync(SyncWire.Join(taskId));

            var joined = (await socket.ReceiveUntilAsync(SyncFrameTypes.Joined))[^1];

            if (FrameType == SyncFrameTypes.Changes)
            {
                var editor = TextMerge.CreateStrategy().LoadReplica(new ReplicaId(Guid.Parse(SyncWire.StringIn(joined, "replicaId")!)), SyncWire.BytesIn(joined, "state") ?? []).Value!;
                var change = editor.Insert(0, SyncCases.CaseText);

                await socket.SendAsync(SyncWire.Changes(taskId, [change.Encoded.ToArray()], editor.Version.Encoded.ToArray()));

                var answer = (await socket.ReceiveUntilAsync(SyncFrameTypes.Answer))[^1];

                Assert.Equal(0, answer.GetProperty("refused").GetArrayLength());
            }
        }
    }
}

/// <summary>
/// A Board-visible write reaches only its own Space's channel: the actor holds a socket on the Space the write names and
/// one on another Space of the same Account (<see cref="CaseRequest.Other"/>); after the write, served over the Session,
/// the first hears <c>tasks-changed</c> naming the Task (the planted signal, so the absence below is about something), and
/// the second hears nothing that names it before a <c>pong</c> sent after the write.
/// </summary>
internal sealed record TasksChangedStaysInItsSpace() : Expectation("tasks-changed is heard in the write's Space and in no other Space of the same Account")
{
    /// <inheritdoc />
    protected override async Task VerifyCoreAsync(IsolationWorld world, CaseRequest request, IsolationSurface surface)
    {
        var elsewhere = request.Other ?? throw new InvalidOperationException("The case needs the Account's view of its other Space.");

        foreach (var (path, _) in request.Paths)
        {
            var taskId = SyncCases.TaskIn(path);

            await using var own = await request.Actor.ConnectSyncAsync(world.Host.Client, SyncCases.SpaceIn(path));
            await using var other = await elsewhere.ConnectSyncAsync(world.Host.Client, elsewhere.SpaceId);

            _ = await own.ReceiveUntilAsync(SyncFrameTypes.Welcome);
            _ = await other.ReceiveUntilAsync(SyncFrameTypes.Welcome);

            var answer = await request.SendAsync(IsolationSurface.Session, path);

            Assert.True(answer.StatusCode == HttpStatusCode.OK, $"{path}: {answer.StatusCode} {answer.Body}");

            var heard = (await own.ReceiveUntilAsync(SyncWire.TasksChangedType))[^1];

            Assert.Contains(taskId, SyncWire.TaskIdsIn(heard));

            await other.SendAsync(SyncWire.Ping());

            var elsewhereHeard = await other.ReceiveUntilAsync(SyncFrameTypes.Pong);

            Assert.DoesNotContain(elsewhereHeard, frame => SyncWire.StringIn(frame, "type") == SyncWire.TasksChangedType);
            Assert.DoesNotContain(elsewhereHeard, frame => frame.GetRawText().Contains(taskId.ToString("D"), StringComparison.OrdinalIgnoreCase));
        }
    }
}
