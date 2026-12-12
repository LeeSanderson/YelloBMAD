namespace Yello.Tests.Client;

/// <summary>
/// Presence on the single-page channel: the page's <c>present</c> and <c>absent</c> are recorded with every frame and
/// answered nothing, and a case says who else has a Task open with <see cref="SendPresence"/>, as the Host's fan-out would.
/// Several pages that must hear each other use <see cref="FakeSyncHub"/> instead.
/// </summary>
internal sealed partial class FakeYelloApi
{
    /// <summary>
    /// Sends <c>presence { taskId, others }</c> on the page's open socket: the full state for the Task, the page's own person
    /// never among <paramref name="others"/>. The type is a literal until the contract declares it.
    /// </summary>
    /// <param name="taskId">The Task.</param>
    /// <param name="others">The other people's Memberships; none for nobody else.</param>
    public void SendPresence(Guid taskId, params Guid[] others)
    {
        if (Volatile.Read(ref _openSocket) is { } socket)
        {
            Send(socket, new { type = "presence", taskId, others });
        }
        else
        {
            throw new InvalidOperationException("The page has no open sync socket to send presence on.");
        }
    }
}
