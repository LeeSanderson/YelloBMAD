using System.Net.Http.Json;
using System.Text.Json;
using Yello.Client.Sync;
using Yello.Contracts.Sync;
using Yello.Contracts.Tasks;
using Yello.Merge;

namespace Yello.Client.Components;

/// <summary>
/// One opened panel's editing session of a Task's description: a local replica of the merge, the changes not yet admitted,
/// and the exchange over the sync channel that sends them and takes back what the editor lacks.
/// </summary>
/// <remarks>
/// <para>
/// <b>Changes, never text.</b> Each input becomes the replica's inserts and deletes (<see cref="TextDiff"/>), so the
/// server only ever receives merge changes. An editor joins the Task over the channel and loads its replica from the state
/// and under the identity the server allocates; it never mints one, and the join carries no text, so its text is its
/// replica's. A Role that may not edit reads the projection over REST.
/// </para>
/// <para>
/// <b>One batch at a time.</b> A batch that gets no answer is kept, in order, for the next send; a batch the server answers
/// has its refused changes withdrawn, latest first, and the changes this replica lacks applied. Other editors' admitted
/// changes arrive and are applied the same way.
/// </para>
/// </remarks>
/// <param name="http">The API client, for a Role that reads.</param>
/// <param name="merge">The merge port.</param>
/// <param name="sync">The tab's sync channel.</param>
/// <param name="spaceId">The Space the Task is in.</param>
/// <param name="taskId">The Task.</param>
internal sealed class DescriptionSession(HttpClient http, ITextMergeStrategy merge, SyncConnection sync, Guid spaceId, Guid taskId)
{
    private const int MostChangesPerBatch = 256;

    // The server refuses a frame over 256 KiB. Base64 grows the changes by a third, and the version and JSON need room.
    private const int MostChangeBytesPerBatch = 160 * 1024;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly List<TextChange> _pending = [];

    private Task<Sent>? _flight;

    private Func<ArrivedFrame, Task>? _arrived;

    // Another editor's change can be relayed between the server's read for the join and the joined frame itself, so it
    // is in neither; it is held until the replica loads, and applying it twice is harmless.
    private List<ArrivedFrame>? _early;

    /// <summary>
    /// What the outcome of one send was.
    /// </summary>
    internal enum Sent
    {
        /// <summary>
        /// Nothing was pending, or a batch was already out.
        /// </summary>
        Nothing,

        /// <summary>
        /// The server answered, or refused the batch outright; the replica now reflects the answer.
        /// </summary>
        Settled,

        /// <summary>
        /// No answer: the batch is kept for the next send.
        /// </summary>
        Failed,
    }

    /// <summary>
    /// Gets the local replica, or <c>null</c> until the editing lease has been granted.
    /// </summary>
    internal ITextReplica? Replica { get; private set; }

    /// <summary>
    /// Gets the projection's text as the read answered it, or <c>null</c> when it was not read.
    /// </summary>
    internal string? ReadText { get; private set; }

    /// <summary>
    /// Gets the editors-per-Task limit when the editing lease was refused at that bound, or <c>null</c>.
    /// </summary>
    internal int? EditorsLimit { get; private set; }

    /// <summary>
    /// Gets a value indicating whether changes are waiting to be admitted.
    /// </summary>
    internal bool HasPending => _pending.Count > 0;

    /// <summary>
    /// Gets a value indicating whether a batch is with the server.
    /// </summary>
    internal bool InFlight => _flight is { IsCompleted: false };

    /// <summary>
    /// Joins the Task for editing and bootstraps the replica from the <c>joined</c> frame; refused at the editors bound, or
    /// for a Role that may not edit, reads the projection instead.
    /// </summary>
    /// <param name="edit">Whether the Role held may edit.</param>
    /// <param name="arrived">What runs when another editor's committed changes arrive.</param>
    /// <param name="cancellationToken">The Space's token.</param>
    /// <returns>A task.</returns>
    internal async Task LoadAsync(bool edit, Func<ArrivedFrame, Task> arrived, CancellationToken cancellationToken)
    {
        if (edit)
        {
            _arrived = arrived;
            _early = [];

            var answer = await sync.JoinAsync(spaceId, new JoinFrame(taskId), arrived, cancellationToken);

            if (answer is { } frame
                && SyncFrames.Joined(frame) is { } joined
                && merge.LoadReplica(new ReplicaId(joined.ReplicaId), joined.State.Span) is { Admission: ChangeAdmission.Admitted, Value: { } replica })
            {
                Replica = replica;

                foreach (var early in _early)
                {
                    ApplyArrived(early);
                }

                _early = null;

                return;
            }

            _early = null;

            // Not editing after all: the link must not rejoin on a reconnect and take a place an editor needs.
            Leave();

            if (answer is { } refused && SyncFrames.BoundLimit(refused) is { } limit)
            {
                EditorsLimit = limit;
            }
        }

        await ReadAsync(cancellationToken);
    }

    /// <summary>
    /// Releases the editing lease.
    /// </summary>
    internal void Leave()
    {
        if (_arrived is { } arrived)
        {
            sync.Leave(taskId, arrived);
        }
    }

    /// <summary>
    /// Records an edit of the field as changes to send.
    /// </summary>
    /// <param name="before">The text the field held, which is the replica's.</param>
    /// <param name="after">The text it holds now.</param>
    internal void Record(string before, string after)
    {
        if (Replica is not null)
        {
            TextDiff.Record(Replica, before, after, _pending);
        }
    }

    /// <summary>
    /// Applies another editor's committed changes to the replica.
    /// </summary>
    /// <param name="arrived">The changes, as the frame carried them.</param>
    internal void ApplyArrived(ArrivedFrame arrived)
    {
        ArgumentNullException.ThrowIfNull(arrived);

        if (Replica is null)
        {
            _early?.Add(arrived);
            return;
        }

        foreach (var bytes in arrived.Changes)
        {
            Apply(bytes);
        }
    }

    private void Apply(ReadOnlyMemory<byte> bytes)
    {
        if (Replica is { } replica && merge.DecodeChange(bytes.Span) is { Admission: ChangeAdmission.Admitted, Value: { } change })
        {
            replica.Apply(change);
        }
    }

    /// <summary>
    /// Sends the next batch of pending changes and settles the answer.
    /// </summary>
    /// <param name="cancellationToken">The Space's token.</param>
    /// <returns>What the send came to.</returns>
    internal Task<Sent> SendAsync(CancellationToken cancellationToken)
    {
        if (Replica is null || InFlight || _pending.Count == 0)
        {
            return Task.FromResult(Sent.Nothing);
        }

        _flight = SendBatchAsync(Replica, cancellationToken);

        return _flight;
    }

    /// <summary>
    /// Lets the batch that is out settle, then sends every pending change, batch by batch, until none is left or a send
    /// fails: what closing the panel owes the person.
    /// </summary>
    /// <param name="cancellationToken">The Space's token.</param>
    /// <returns>A task.</returns>
    internal async Task DrainAsync(CancellationToken cancellationToken)
    {
        if (_flight is { IsCompleted: false } flight)
        {
            await flight;
        }

        var sent = Sent.Settled;

        while (sent == Sent.Settled)
        {
            sent = await SendAsync(cancellationToken);
        }
    }

    private async Task ReadAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var response = await http.GetAsync(new Uri(TaskRoutes.DescriptionOf(spaceId, taskId), UriKind.Relative), cancellationToken);

            if (response.IsSuccessStatusCode
                && await response.Content.ReadFromJsonAsync<TaskDescriptionResponse>(JsonOptions, cancellationToken) is { } read)
            {
                ReadText = read.Text;
            }
        }
        catch (Exception exception) when (exception is OperationCanceledException or HttpRequestException or JsonException or NotSupportedException)
        {
            // Unread: the region shows its heading and nothing more; the disconnection message is not this panel's.
        }
    }

    private async Task<Sent> SendBatchAsync(ITextReplica replica, CancellationToken cancellationToken)
    {
        var batch = NextBatch();
        var answer = await sync.SendChangesAsync(new ChangesFrame(taskId, [.. batch.Select(change => change.Encoded)], replica.Version.Encoded), cancellationToken);

        if (answer is not { } frame)
        {
            return Sent.Failed;
        }

        // A refused frame is the server's final word on the whole batch (not a batch, the Role lowered, the Task gone).
        Settle(replica, batch, SyncFrames.Answered(frame) ?? new AnswerFrame(taskId, [.. Enumerable.Range(0, batch.Count)], ReadOnlyMemory<byte>.Empty, []));

        return Sent.Settled;
    }

    /// <summary>
    /// The oldest pending changes that fit one batch by count and by bytes; at least one, so a single oversized change is
    /// still sent and refused rather than held for ever.
    /// </summary>
    private List<TextChange> NextBatch()
    {
        var batch = new List<TextChange>();
        var bytes = 0;

        while (batch.Count < _pending.Count
            && batch.Count < MostChangesPerBatch
            && (batch.Count == 0 || bytes + _pending[batch.Count].Encoded.Length <= MostChangeBytesPerBatch))
        {
            var change = _pending[batch.Count];

            batch.Add(change);
            bytes += change.Encoded.Length;
        }

        return batch;
    }

    private void Settle(ITextReplica replica, List<TextChange> batch, AnswerFrame answer)
    {
        var refused = answer.Refused.Where(position => position >= 0 && position < batch.Count).Select(position => batch[position]).ToHashSet();

        _pending.RemoveRange(0, batch.Count);
        Withdraw(replica, batch, refused);
        foreach (var bytes in answer.Missing)
        {
            Apply(bytes);
        }
    }

    /// <summary>
    /// Takes back the refused changes, latest first, as the port requires. One that a later, still unsent change builds on
    /// takes those later changes back with it: they were typed on text the server never accepted.
    /// </summary>
    private void Withdraw(ITextReplica replica, List<TextChange> batch, HashSet<TextChange> refused)
    {
        foreach (var change in Enumerable.Reverse(batch).Where(refused.Contains))
        {
            try
            {
                replica.Withdraw(change.Id);
            }
            catch (InvalidOperationException)
            {
                foreach (var later in Enumerable.Reverse(_pending))
                {
                    TryWithdraw(replica, later);
                }

                _pending.Clear();
                TryWithdraw(replica, change);
            }
        }
    }

    private static void TryWithdraw(ITextReplica replica, TextChange change)
    {
        try
        {
            replica.Withdraw(change.Id);
        }
        catch (InvalidOperationException)
        {
            // Another change still builds on it; it stays, and the replica converges with the server through the merge.
        }
    }
}
