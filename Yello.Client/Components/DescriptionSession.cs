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
/// <b>One batch at a time.</b> A batch that gets no answer is kept, in order, for the next send. A batch's answer is handed
/// back to the editor, which settles it between reading and writing its field: refused changes are withdrawn, latest first,
/// and the changes this replica lacks are applied.
/// </para>
/// <para>
/// <b>A deleted Task ends the session where it stands.</b> Nothing more is sent and nothing pending is withdrawn: what the
/// person typed stays in the replica, for the panel to keep on screen.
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

    private Task<Batch?>? _flight;

    private SyncEditorLink.Callbacks? _callbacks;

    // Another editor's change can be relayed between the server's read for the join and the joined frame itself, so it
    // is in neither; it is held until the replica loads, and applying it twice is harmless.
    private List<ArrivedFrame>? _early;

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
    /// Gets a value indicating whether the Task was deleted while this session edited it.
    /// </summary>
    internal bool Deleted { get; private set; }

    /// <summary>
    /// Gets how many changes the server sent that this replica refused.
    /// </summary>
    internal int Diverged { get; private set; }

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
    /// <param name="deleted">What runs when the Task is deleted while it is being edited.</param>
    /// <param name="cancellationToken">The Space's token.</param>
    /// <returns>A task.</returns>
    internal async Task LoadAsync(bool edit, Func<ArrivedFrame, Task> arrived, Func<Task> deleted, CancellationToken cancellationToken)
    {
        if (edit)
        {
            _callbacks = new SyncEditorLink.Callbacks(arrived, () => TaskDeletedAsync(deleted));
            _early = [];

            var answer = await sync.JoinAsync(spaceId, new JoinFrame(taskId), _callbacks, cancellationToken);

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
        if (_callbacks is { } callbacks)
        {
            sync.Leave(taskId, callbacks);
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

    /// <summary>
    /// Sends the next batch of pending changes and waits for what it came to, without settling it.
    /// </summary>
    /// <param name="cancellationToken">The Space's token.</param>
    /// <returns>The batch and its answer to settle, or <c>null</c> when nothing was sent or no answer came.</returns>
    internal Task<Batch?> SendAsync(CancellationToken cancellationToken)
    {
        if (Replica is null || Deleted || InFlight || _pending.Count == 0)
        {
            return Task.FromResult<Batch?>(null);
        }

        _flight = SendBatchAsync(Replica, cancellationToken);

        return _flight;
    }

    /// <summary>
    /// Settles a batch's answer: the batch leaves the pending changes, the refused ones are withdrawn, and the changes this
    /// replica lacks are applied. An answer that says the Task was deleted settles nothing.
    /// </summary>
    /// <param name="batch">The batch and its answer.</param>
    internal void Settle(Batch batch)
    {
        ArgumentNullException.ThrowIfNull(batch);

        if (Replica is not { } replica || Deleted)
        {
            return;
        }

        // A refused frame is the server's final word on the whole batch (not a batch, the Role lowered).
        var answer = SyncFrames.Answered(batch.Answer) ?? new AnswerFrame(taskId, [.. Enumerable.Range(0, batch.Changes.Count)], ReadOnlyMemory<byte>.Empty, []);
        var refused = answer.Refused.Where(position => position >= 0 && position < batch.Changes.Count).Select(position => batch.Changes[position]).ToList();

        _pending.RemoveRange(0, batch.Changes.Count);
        Withdraw(replica, batch.Changes, refused);

        foreach (var bytes in answer.Missing)
        {
            Apply(bytes);
        }
    }

    /// <summary>
    /// Lets the batch that is out settle, then sends every pending change, batch by batch, until none is left or a send
    /// fails: what closing the panel owes the person.
    /// </summary>
    /// <param name="cancellationToken">The Space's token.</param>
    /// <returns>A task.</returns>
    internal async Task DrainAsync(CancellationToken cancellationToken)
    {
        if (_flight is { IsCompleted: false } flight && await flight is { } outstanding)
        {
            Settle(outstanding);
        }

        while (await SendAsync(cancellationToken) is { } batch)
        {
            Settle(batch);
        }
    }

    private Task TaskDeletedAsync(Func<Task> deleted)
    {
        if (Deleted)
        {
            return Task.CompletedTask;
        }

        Deleted = true;
        Leave();

        return deleted();
    }

    private void Apply(ReadOnlyMemory<byte> bytes)
    {
        if (Replica is not { } replica)
        {
            return;
        }

        // A change the server admitted that this replica refuses means the two have diverged; re-bootstrapping is
        // reconciliation's, so it is only counted here.
        if (merge.DecodeChange(bytes.Span) is not { Admission: ChangeAdmission.Admitted, Value: { } change } || replica.Apply(change) != ChangeAdmission.Admitted)
        {
            Diverged++;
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

    private async Task<Batch?> SendBatchAsync(ITextReplica replica, CancellationToken cancellationToken)
    {
        var batch = NextBatch();
        var answer = await sync.SendChangesAsync(new ChangesFrame(taskId, [.. batch.Select(change => change.Encoded)], replica.Version.Encoded), cancellationToken);

        // No answer keeps the batch for the next send. The Task deleted under it keeps it too: it was never refused.
        return answer is not { } frame || SyncFrames.TaskDeleted(frame) ? null : new Batch(batch, frame);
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

    /// <summary>
    /// Takes back the refused changes, latest first, as the port requires. A refused change that a later, still unsent
    /// change builds on cannot be taken back alone: the pending changes are taken back latest first only until it can, so
    /// changes that do not build on it stay.
    /// </summary>
    private void Withdraw(ITextReplica replica, List<TextChange> batch, List<TextChange> refused)
    {
        foreach (var change in Enumerable.Reverse(batch).Where(refused.Contains))
        {
            while (!TryWithdraw(replica, change) && _pending.Count > 0)
            {
                var latest = _pending[^1];

                _pending.RemoveAt(_pending.Count - 1);
                TryWithdraw(replica, latest);
            }
        }
    }

    private static bool TryWithdraw(ITextReplica replica, TextChange change)
    {
        try
        {
            replica.Withdraw(change.Id);

            return true;
        }
        catch (InvalidOperationException)
        {
            // Another change still builds on it.
            return false;
        }
    }

    /// <summary>
    /// A batch sent and the frame that answered it: an <c>answer</c>, or a <c>refused</c> that refuses it whole.
    /// </summary>
    /// <param name="Changes">The changes the batch carried, in order.</param>
    /// <param name="Answer">The frame.</param>
    internal sealed record Batch(List<TextChange> Changes, JsonElement Answer);
}
