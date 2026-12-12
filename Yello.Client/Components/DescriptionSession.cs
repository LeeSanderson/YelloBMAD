using System.Text.Json;
using Yello.Client.Sync;
using Yello.Contracts;
using Yello.Contracts.Sync;
using Yello.Merge;

namespace Yello.Client.Components;

/// <summary>
/// The editing session of one Task's description in the active Space: a local replica of the merge, the changes not yet
/// admitted, and the exchange over the sync channel that sends them and takes back what the replica lacks. Held by the
/// <see cref="DescriptionBuffer"/>, so it outlives the panel that opened it while anything is unsent.
/// </summary>
/// <remarks>
/// <para>
/// <b>Changes, never text.</b> Each input becomes the replica's inserts and deletes (<see cref="TextDiff"/>), so the
/// server only ever receives merge changes. An editor joins the Task over the channel and loads its replica from the state
/// and under the identity the server allocates; it never mints one, and the join carries no text, so its text is its
/// replica's. A Role that may not edit reads the projection over REST.
/// </para>
/// <para>
/// <b>One batch at a time.</b> A batch that gets no answer is kept, in order, for the next send. A batch's answer is settled
/// between reading and writing the panel's field, when a panel shows it: refused changes are withdrawn, latest first, and the
/// changes this replica lacks are applied.
/// </para>
/// <para>
/// <b>On every new connection it joins again with the identity and version it holds</b>, rebuilds its replica from the
/// server's whole state with its own unsent changes applied on top, and sends those at once. The server admits a change it
/// already holds without appending it, so a resend never duplicates. A rebuild keeps the identity: the rebuilt replica
/// holds every change this one sent and the server kept, so its counter is never behind them; an identity it withdrew and
/// the server never held may be issued again, which no replica can mistake, since none ever saw it.
/// </para>
/// <para>
/// <b>What was typed while disconnected is never dropped in silence.</b> A refusal of it, a rejoin refused at the editors
/// bound or a rebuild that cannot take it back ends the session in a failure that keeps the text on screen. A refusal of a
/// change typed while connected is still taken back without a word, as it always was.
/// </para>
/// <para>
/// <b>A deleted Task ends the session where it stands.</b> Nothing more is sent and nothing pending is withdrawn: what the
/// person typed stays in the replica, for the panel to keep on screen.
/// </para>
/// <para>
/// <b>Bound to the Session it was filled under.</b> Nothing is sent once that Session has ended, whatever order the purges
/// ran in: a session that outlived its Session must not send one person's text under the next one's.
/// </para>
/// <para>
/// <b>A Role lowered under it ends it</b> (<see cref="Demote"/>): the lease is let go, nothing pending is sent, and the
/// person's own unsent text is kept to be shown as not saved rather than withdrawn in silence.
/// </para>
/// </remarks>
internal sealed class DescriptionSession
{
    private const int MostChangesPerBatch = 256;

    // The server refuses a frame over 256 KiB. Base64 grows the changes by a third, and the version and JSON need room.
    private const int MostChangeBytesPerBatch = 160 * 1024;

    private readonly HttpClient _http;

    private readonly ITextMergeStrategy _merge;

    private readonly SyncConnection _sync;

    private readonly Action<DescriptionSession> _idle;

    private readonly Func<bool> _sessionHolds;

    private readonly List<TextChange> _pending = [];

    private readonly SyncEditorLink.Callbacks _callbacks;

    private Task<Batch?>? _flight;

    private IDescriptionView? _view;

    private bool _joining;

    private bool _rebuilding;

    private bool _rebuildWanted;

    // The unsent changes a new connection found: each must be answered before "sent" is said, and none may be refused in
    // silence.
    private int _unconfirmed;

    // Another editor's change can be relayed between the server's read for the join and the joined frame itself, so it
    // is in neither; it is held until the replica loads, and applying it twice is harmless.
    private List<ArrivedFrame>? _early;

    /// <summary>
    /// Initializes a new instance of the <see cref="DescriptionSession"/> class.
    /// </summary>
    /// <param name="http">The API client, for a Role that reads.</param>
    /// <param name="merge">The merge port.</param>
    /// <param name="sync">The tab's sync channel.</param>
    /// <param name="spaceId">The Space the Task is in.</param>
    /// <param name="taskId">The Task.</param>
    /// <param name="idle">Told when nothing is left to send and no panel shows the session.</param>
    /// <param name="sessionHolds">Whether the Session the session was filled under is still the tab's.</param>
    internal DescriptionSession(HttpClient http, ITextMergeStrategy merge, SyncConnection sync, Guid spaceId, Guid taskId, Action<DescriptionSession> idle, Func<bool> sessionHolds)
    {
        _http = http;
        _merge = merge;
        _sync = sync;
        SpaceId = spaceId;
        TaskId = taskId;
        _idle = idle;
        _sessionHolds = sessionHolds;
        _callbacks = new SyncEditorLink.Callbacks(ArrivedAsync, DeletedAsync, ReconnectRejoin, RejoinedAsync);
    }

    /// <summary>
    /// Gets the Space the Task is in.
    /// </summary>
    internal Guid SpaceId { get; }

    /// <summary>
    /// Gets the Task.
    /// </summary>
    internal Guid TaskId { get; }

    /// <summary>
    /// Gets the local replica, or <c>null</c> until the editing lease has been granted.
    /// </summary>
    internal ITextReplica? Replica { get; private set; }

    /// <summary>
    /// Gets the projection's text as the read answered it, or <c>null</c> when it was not read.
    /// </summary>
    internal string? ReadText { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the projection's read failed, as opposed to answering an empty description.
    /// </summary>
    internal bool ReadFailed { get; private set; }

    /// <summary>
    /// Gets the editors-per-Task limit when the editing lease was refused at that bound, or <c>null</c>.
    /// </summary>
    internal int? EditorsLimit { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the Task was deleted while this session edited it.
    /// </summary>
    internal bool Deleted { get; private set; }

    /// <summary>
    /// Gets the person's text when changes typed while disconnected could not be sent, or <c>null</c>.
    /// </summary>
    internal string? Unsent { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the failure in <see cref="Unsent"/> may be tried again: a rejoin refused at the bound
    /// may find a place later, a refused change will be refused again.
    /// </summary>
    internal bool Retryable { get; private set; }

    /// <summary>
    /// Gets how many times changes typed while disconnected were all admitted: the panel says so once for each.
    /// </summary>
    internal int Sent { get; private set; }

    /// <summary>
    /// Gets a value indicating whether changes are waiting to be admitted.
    /// </summary>
    internal bool HasPending => _pending.Count > 0;

    /// <summary>
    /// Gets a value indicating whether a batch is with the server.
    /// </summary>
    internal bool InFlight => _flight is { IsCompleted: false };

    /// <summary>
    /// Gets a value indicating whether the session was discarded with its Space or its Session: it never sends again.
    /// </summary>
    internal bool Discarded { get; private set; }

    /// <summary>
    /// Gets the person's own text a lowered Role left unsent, shown as not saved; <c>null</c> when there was none.
    /// </summary>
    internal string? NotSaved { get; private set; }

    /// <summary>
    /// Gets a value indicating whether a lowered Role ended the session.
    /// </summary>
    internal bool Demoted { get; private set; }

    private bool Open => !Deleted && !Discarded && !Demoted && Unsent is null;

    private bool CanSend => Open && !InFlight && HasPending && _sessionHolds();

    /// <summary>
    /// Gets a value indicating whether the session can be dropped: nothing unsent, nothing out, and no failure to show.
    /// </summary>
    internal bool Settled => !HasPending && !InFlight && Unsent is null;

    /// <summary>
    /// Gets a value indicating whether the session ended in a failure that trying again cannot mend.
    /// </summary>
    internal bool FailedForGood => Unsent is not null && !Retryable;

    /// <summary>
    /// Joins the Task for editing and bootstraps the replica from the <c>joined</c> frame; refused at the editors bound, or
    /// for a Role that may not edit, reads the projection instead. A session that already holds a replica, or is waiting for
    /// the channel to come back to join, does nothing.
    /// </summary>
    /// <param name="edit">Whether the Role held may edit.</param>
    /// <param name="cancellationToken">The Space's token.</param>
    /// <returns>A task.</returns>
    internal async Task LoadAsync(bool edit, CancellationToken cancellationToken)
    {
        if (Replica is not null || _joining || Deleted)
        {
            return;
        }

        if (!edit || !await JoinAsync(cancellationToken))
        {
            await ReadAsync(cancellationToken);
        }
    }

    /// <summary>
    /// Joins for editing; held for the reconnect while the channel is down, when the text is read meanwhile.
    /// </summary>
    /// <returns>Whether the replica loaded.</returns>
    private async Task<bool> JoinAsync(CancellationToken cancellationToken)
    {
        _early = [];
        _joining = true;

        var answer = await _sync.JoinAsync(SpaceId, new JoinFrame(TaskId), _callbacks, cancellationToken);

        if (answer is null && _sync.Status.State is SyncState.Down or SyncState.Failed && !Discarded)
        {
            return false;
        }

        _joining = false;

        if (answer is { } frame && Bootstrap(frame))
        {
            return true;
        }

        _early = null;

        // Not editing after all: the link must not rejoin on a reconnect and take a place an editor needs.
        Leave();

        if (answer is { } refused && SyncFrames.BoundLimit(refused) is { } limit)
        {
            EditorsLimit = limit;
        }

        return false;
    }

    /// <summary>
    /// Reads the projection again, after a read that failed.
    /// </summary>
    /// <param name="cancellationToken">The Space's token.</param>
    /// <returns>A task.</returns>
    internal Task ReadAgainAsync(CancellationToken cancellationToken) => ReadAsync(cancellationToken);

    /// <summary>
    /// A panel shows this session from now on, and is where its changes are applied.
    /// </summary>
    /// <param name="view">The panel's editor.</param>
    internal void Attach(IDescriptionView view) => _view = view;

    /// <summary>
    /// The panel showing this session closed.
    /// </summary>
    /// <param name="view">The panel's editor.</param>
    internal void Detach(IDescriptionView view)
    {
        if (ReferenceEquals(_view, view))
        {
            _view = null;
        }
    }

    /// <summary>
    /// Releases the editing lease.
    /// </summary>
    internal void Leave() => _sync.Leave(TaskId, _callbacks);

    /// <summary>
    /// The person's own text the server never admitted, taken from the field first: what a panel that is about to go
    /// keeps on screen. Another person's text is never in it.
    /// </summary>
    /// <returns>The text, or <c>null</c> when there is none.</returns>
    internal string? Unsaved()
    {
        _view?.Freeze();

        // Never Unsent: it is the whole field, other people's admitted text included.
        if (Replica is not { } replica)
        {
            return NotSaved;
        }

        var (_, own) = DescriptionUnsaved.Split(_merge, replica, _pending);

        return own.Length > 0 ? own : NotSaved;
    }

    /// <summary>
    /// The Role no longer lets the person edit: the lease goes, nothing pending is sent, the description is what the server
    /// admitted, and the person's own unsent text is kept as <see cref="NotSaved"/>. Called with the field already frozen.
    /// </summary>
    internal void Demote()
    {
        if (Demoted || Discarded || Replica is not { } replica)
        {
            return;
        }

        var (admitted, own) = DescriptionUnsaved.Split(_merge, replica, _pending);

        Demoted = true;

        // A batch already refused was taken off the replica, so its words are not in own; the failure that kept them, the
        // whole field as it was, stays on screen as it is rather than being relabelled as the person's own text.
        if (own.Length > 0)
        {
            NotSaved = own;
            Unsent = null;
        }

        Retryable = false;
        _unconfirmed = 0;
        _pending.Clear();
        Leave();
        ReadText = admitted;
        Replica = null;
    }

    /// <summary>
    /// The Space or the Session ended: the session never sends again.
    /// </summary>
    internal void Discard()
    {
        Discarded = true;
        _pending.Clear();
        _view = null;
    }

    /// <summary>
    /// Records an edit of the field as changes to send.
    /// </summary>
    /// <param name="before">The text the field held, which is the replica's.</param>
    /// <param name="after">The text it holds now.</param>
    internal void Record(string before, string after)
    {
        if (Replica is not null && !Discarded)
        {
            TextDiff.Record(Replica, before, after, _pending);
        }
    }

    /// <summary>
    /// Sends what is pending, one batch at a time, each as soon as the one before is answered, and settles each answer
    /// through the panel when one shows the session. A batch that gets no answer stays pending for the next connection.
    /// </summary>
    /// <param name="cancellationToken">The Space's token.</param>
    /// <returns>A task.</returns>
    internal async Task FlushAsync(CancellationToken cancellationToken)
    {
        while (await SendAsync(cancellationToken) is { } batch)
        {
            if (Discarded || Deleted)
            {
                return;
            }

            await ChangeAsync(() => Settle(batch));
        }

        IdleIfUnseen();
    }

    /// <summary>
    /// Lets the batch that is out settle, then sends every pending change, batch by batch, until none is left or a send
    /// fails: what closing the panel owes the person while the channel is up.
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

    /// <summary>
    /// The person asked to try again after a rejoin was refused at the editors bound: one more join.
    /// </summary>
    /// <param name="cancellationToken">The Space's token.</param>
    /// <returns>A task.</returns>
    internal async Task TryAgainAsync(CancellationToken cancellationToken)
    {
        if (!Retryable || Discarded)
        {
            return;
        }

        var answer = await _sync.JoinAsync(SpaceId, Rejoin(), _callbacks, cancellationToken);

        if (answer is { } frame)
        {
            await RejoinedAsync(frame);
        }
    }

    private JoinFrame Rejoin() => Replica is { } replica ? new JoinFrame(TaskId, replica.Id.Value, replica.Version.Encoded) : new JoinFrame(TaskId);

    // A new connection's join: a rebuild's join sent on the connection that went will never be answered, so the answer to
    // this one is a reconnect's.
    private JoinFrame ReconnectRejoin()
    {
        _rebuilding = false;

        return Rejoin();
    }

    /// <summary>
    /// The answer to a join sent on a new connection, or for a rebuild: the server's whole state to rebuild from, or why
    /// the Task can no longer be edited.
    /// </summary>
    private async Task RejoinedAsync(JsonElement frame)
    {
        var reconnected = !_rebuilding;

        _rebuilding = false;

        if (Discarded)
        {
            return;
        }

        if (SyncFrames.Joined(frame) is { } joined)
        {
            await ChangeAsync(() => Rebuild(joined, reconnected));

            // Not awaited: this runs on the channel's read loop, which must stay free to read the batch's answer.
            _ = FlushAsync(CancellationToken.None);

            return;
        }

        if (SyncFrames.Refused(frame) == ProblemTypes.NotAvailable)
        {
            await DeletedAsync();

            return;
        }

        await ChangeAsync(() => Fail(SyncFrames.BoundLimit(frame)));
    }

    /// <summary>
    /// Loads the server's state under this session's identity and applies the unsent changes on top. The first join of a
    /// session held while the channel was down loads it the same way, with nothing on top.
    /// </summary>
    private void Rebuild(JoinedFrame joined, bool reconnected)
    {
        _joining = false;

        if (Replica is null)
        {
            if (!Bootstrap(joined))
            {
                Fail(limit: null);
                return;
            }

            Unsent = null;
            Retryable = false;
            EditorsLimit = null;
            return;
        }

        if (_merge.LoadReplica(Replica.Id, joined.State.Span) is not { Admission: ChangeAdmission.Admitted, Value: { } rebuilt }
            || !_pending.TrueForAll(change => rebuilt.Apply(change) == ChangeAdmission.Admitted))
        {
            Fail(limit: null);
            return;
        }

        Replica = rebuilt;
        Unsent = null;
        Retryable = false;
        EditorsLimit = null;
        _unconfirmed = reconnected ? _pending.Count : _unconfirmed;
    }

    private bool Bootstrap(JsonElement frame) => SyncFrames.Joined(frame) is { } joined && Bootstrap(joined);

    private bool Bootstrap(JoinedFrame joined)
    {
        if (_merge.LoadReplica(new ReplicaId(joined.ReplicaId), joined.State.Span) is not { Admission: ChangeAdmission.Admitted, Value: { } replica })
        {
            return false;
        }

        Replica = replica;
        _joining = false;

        foreach (var early in _early ?? [])
        {
            ApplyArrived(early);
        }

        _early = null;

        return true;
    }

    /// <summary>
    /// The Task can no longer be edited here. With unsent text, that text is kept on screen and nothing more is sent; with
    /// none, the region becomes the one a Role that reads gets, the bound stated when it was the reason.
    /// </summary>
    private void Fail(int? limit)
    {
        _unconfirmed = 0;
        EditorsLimit = limit;
        Leave();

        if (!HasPending && Unsent is null)
        {
            ReadText = Replica?.Text ?? ReadText;
            Replica = null;
            Retryable = false;
            return;
        }

        Unsent = Replica?.Text ?? Unsent ?? string.Empty;
        Retryable = limit is not null;
    }

    /// <summary>
    /// Applies another editor's committed changes to the replica. A change the replica refuses means the two have
    /// diverged: the session joins again for the server's whole state and rebuilds.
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

        var diverged = false;

        foreach (var bytes in arrived.Changes)
        {
            diverged |= !Apply(bytes);
        }

        if (diverged)
        {
            _ = RebuildAsync();
        }
    }

    private async Task RebuildAsync()
    {
        if (_rebuilding || _rebuildWanted)
        {
            return;
        }

        _rebuildWanted = true;

        try
        {
            // A rebuild's answer must not be taken for a batch's, so it waits for the batch out.
            if (_flight is { IsCompleted: false } flight)
            {
                await flight;
            }

            // Set before the join goes: its answer can be read before this method resumes.
            _rebuilding = true;

            if (!await _sync.RejoinAsync(TaskId, _callbacks, Rejoin()))
            {
                _rebuilding = false;
            }
        }
        finally
        {
            _rebuildWanted = false;
        }
    }

    /// <summary>
    /// Sends the next batch of pending changes and waits for what it came to, without settling it.
    /// </summary>
    /// <param name="cancellationToken">The Space's token.</param>
    /// <returns>The batch and its answer to settle, or <c>null</c> when nothing was sent or no answer came.</returns>
    internal Task<Batch?> SendAsync(CancellationToken cancellationToken)
    {
        if (!CanSend || Replica is not { } replica)
        {
            return Task.FromResult<Batch?>(null);
        }

        _flight = SendBatchAsync(replica, cancellationToken);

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

        // Closing the panel drains the batch out while the flush that sent it is still waiting on it: both settle it, and
        // the second must not take its changes off the pending ones again.
        if (batch.Settled || Replica is not { } replica || Deleted || Discarded)
        {
            return;
        }

        batch.Settled = true;

        // A refused frame is the server's final word on the whole batch (not a batch, the Role lowered).
        var answer = SyncFrames.Answered(batch.Answer) ?? new AnswerFrame(TaskId, [.. Enumerable.Range(0, batch.Changes.Count)], ReadOnlyMemory<byte>.Empty, []);
        var refused = answer.Refused.Where(position => position >= 0 && position < batch.Changes.Count).Select(position => batch.Changes[position]).ToList();

        if (_unconfirmed > 0 && refused.Count > 0)
        {
            // Taken before the withdrawal, which takes the person's words off the replica. The lease goes too: a rejoin on
            // the next connection would rebuild the replica and clear the failure before the person had copied the text.
            Unsent = replica.Text;
            Retryable = false;
            _unconfirmed = 0;
            Leave();
        }

        _pending.RemoveRange(0, batch.Changes.Count);
        Withdraw(replica, batch.Changes, refused);

        foreach (var bytes in answer.Missing)
        {
            Apply(bytes);
        }

        Confirm(batch.Changes.Count);
    }

    private void Confirm(int answered)
    {
        if (_unconfirmed <= 0)
        {
            return;
        }

        _unconfirmed -= answered;

        if (_unconfirmed <= 0)
        {
            _unconfirmed = 0;
            Sent++;
        }
    }

    private Task ArrivedAsync(ArrivedFrame arrived) => ChangeAsync(() => ApplyArrived(arrived));

    private async Task DeletedAsync()
    {
        if (Deleted)
        {
            return;
        }

        Deleted = true;
        _joining = false;
        _unconfirmed = 0;
        Leave();

        if (_view is { } view)
        {
            await view.DeletedAsync();
        }
    }

    /// <summary>
    /// Runs a change to the replica in the panel that shows the session, between reading and writing its field, or
    /// directly when no panel shows it.
    /// </summary>
    private Task ChangeAsync(Action change)
    {
        if (_view is { } view)
        {
            return view.ChangeAsync(change);
        }

        change();

        return Task.CompletedTask;
    }

    private void IdleIfUnseen()
    {
        if (_view is null && Settled)
        {
            _idle(this);
        }
    }

    private bool Apply(ReadOnlyMemory<byte> bytes)
    {
        if (Replica is not { } replica)
        {
            return true;
        }

        return _merge.DecodeChange(bytes.Span) is { Admission: ChangeAdmission.Admitted, Value: { } change } && replica.Apply(change) == ChangeAdmission.Admitted;
    }

    private async Task ReadAsync(CancellationToken cancellationToken)
    {
        var (text, failed) = await DescriptionRead.ReadAsync(_http, SpaceId, TaskId, cancellationToken);

        ReadText = text ?? ReadText;
        ReadFailed = failed;
    }

    private async Task<Batch?> SendBatchAsync(ITextReplica replica, CancellationToken cancellationToken)
    {
        var batch = NextBatch();
        var answer = await _sync.SendChangesAsync(new ChangesFrame(TaskId, [.. batch.Select(change => change.Encoded)], replica.Version.Encoded), cancellationToken);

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
    internal sealed record Batch(List<TextChange> Changes, JsonElement Answer)
    {
        /// <summary>
        /// Gets or sets a value indicating whether the answer has been settled.
        /// </summary>
        internal bool Settled { get; set; }
    }
}
