namespace Yello.Merge.Sequence;

/// <summary>
/// One replica of a plain-text sequence merge: every character has a unique identity, inserts name the character they
/// follow, deletes name the characters they remove, and deleted characters stay as hidden placeholders. Applying the same
/// set of changes in any order gives the same text.
/// </summary>
/// <remarks>
/// A change whose anchor or targets have not arrived is held, counted in <see cref="Version"/> and applied as soon as they
/// do, so delivery order never matters and nothing is ever asked for twice.
/// </remarks>
internal sealed class SequenceReplica(ReplicaId id) : ITextReplica
{
    private readonly Document _document = new();
    private readonly Dictionary<ChangeId, TextChange> _held = [];
    private readonly HashSet<ChangeId> _withdrawn = [];
    private readonly List<HeldChange> _applied = [];
    private readonly Dictionary<ChangeId, HeldChange> _waiting = [];
    private readonly Dictionary<ElementId, List<HeldChange>> _waitingOn = [];
    private ReplicaVersion? _version;

    public ReplicaId Id { get; } = id;

    public string Text => _document.Text;

    public ReplicaVersion Version => _version ??= HeldChanges.Of(_held.Keys).ToVersion();

    /// <summary>
    /// The last sequence number this replica issued, withdrawn ones included, so a resumed replica never issues one again.
    /// </summary>
    internal long LastSequence { get; private set; }

    /// <summary>
    /// The Lamport clock: at least every character identity this replica has applied.
    /// </summary>
    internal long Clock { get; private set; }

    internal IReadOnlyCollection<ChangeId> Withdrawn => _withdrawn;

    /// <summary>
    /// Every change held, applied ones in the order applied, then those still waiting.
    /// </summary>
    internal IEnumerable<TextChange> Held => _applied.Concat(_waiting.Values).Select(held => held.Change);

    public TextChange Insert(int index, string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var scalars = Scalars.FromUtf16(text) ?? throw new ArgumentException("The text holds an unpaired surrogate.", nameof(text));

        if (scalars.Count == 0)
        {
            throw new ArgumentException("There is nothing to insert.", nameof(text));
        }

        RequireBoundary(index, nameof(index));

        // A clock pushed this high by a received change would wrap to negative identities that every other replica refuses.
        if (Clock > long.MaxValue - scalars.Count)
        {
            throw new InvalidOperationException("The document's character identities are exhausted.");
        }

        return Commit(new InsertBody(NextChangeId(), _document.VisibleBefore(index), Clock + 1, scalars));
    }

    public TextChange Delete(int index, int length)
    {
        RequireBoundary(index, nameof(index));

        if (length <= 0 || length > Text.Length - index)
        {
            throw new ArgumentOutOfRangeException(nameof(length), length, "The range must be non-empty and inside the text.");
        }

        RequireBoundary(index + length, nameof(length));

        return Commit(new DeleteBody(NextChangeId(), _document.VisibleRuns(index, length)));
    }

    public ChangeAdmission Apply(TextChange change) => Receive(change, strict: false);

    public ChangeAdmission Admit(TextChange change) => Receive(change, strict: true);

    private ChangeAdmission Receive(TextChange change, bool strict)
    {
        ArgumentNullException.ThrowIfNull(change);

        var (admission, body) = ChangeCodec.Decode(change.Encoded.Span);

        if (admission != ChangeAdmission.Admitted)
        {
            return admission;
        }

        if (body!.Id != change.Id)
        {
            return ChangeAdmission.Malformed;
        }

        // A second, different payload under an identity already held would leave replicas keeping whichever came first.
        if (_held.TryGetValue(body.Id, out var held))
        {
            return held.Encoded.Span.SequenceEqual(change.Encoded.Span) ? ChangeAdmission.Admitted : ChangeAdmission.Malformed;
        }

        if (_withdrawn.Contains(body.Id))
        {
            return ChangeAdmission.Admitted;
        }

        if (CollidesWithHeldCharacters(body))
        {
            return ChangeAdmission.Malformed;
        }

        if (strict && Unplaceable(body) is { } refusal)
        {
            return refusal;
        }

        if (body.Id.Origin == Id)
        {
            LastSequence = Math.Max(LastSequence, body.Id.Sequence);
        }

        Hold(new HeldChange(change, body));

        return ChangeAdmission.Admitted;
    }

    public IReadOnlyList<TextChange> ChangesMissingFrom(ReplicaVersion version)
    {
        ArgumentNullException.ThrowIfNull(version);

        var (admission, held) = HeldChanges.Read(version.Encoded.Span);

        if (admission != ChangeAdmission.Admitted)
        {
            throw new ArgumentException($"The version is not one this build can read ({admission}).", nameof(version));
        }

        return [.. Held.Where(change => !held!.Contains(change.Id))];
    }

    public ReadOnlyMemory<byte> EncodeState() => ReplicaState.Encode(this);

    public void Withdraw(ChangeId change)
    {
        if (change.Origin != Id)
        {
            throw new ArgumentException("Only this replica's own edits can be withdrawn.", nameof(change));
        }

        var index = _applied.FindIndex(held => held.Change.Id == change);
        var withdrawn = index >= 0 ? _applied[index] : _waiting.GetValueOrDefault(change);

        if (withdrawn is null)
        {
            return;
        }

        if (HasDependents(withdrawn))
        {
            throw new InvalidOperationException("A later edit builds on this one's text. Withdraw the later edits first, the latest first.");
        }

        if (index >= 0)
        {
            withdrawn.Body.TakeBackFrom(_document);
            _applied.RemoveAt(index);
        }
        else
        {
            // Still waiting, so it never reached the document: it only has to stop waiting.
            _waiting.Remove(change);

            foreach (var waiters in _waitingOn.Values)
            {
                waiters.Remove(withdrawn);
            }
        }

        _held.Remove(change);
        _withdrawn.Add(change);
        _version = null;
    }

    /// <summary>
    /// Restores what a resumed replica must not forget: the sequence numbers and clock it already used, and which of its
    /// changes it withdrew.
    /// </summary>
    internal void Resume(long lastSequence, long clock, IEnumerable<ChangeId> withdrawn)
    {
        LastSequence = Math.Max(LastSequence, lastSequence);
        Clock = Math.Max(Clock, clock);
        _withdrawn.UnionWith(withdrawn);
    }

    private void RequireBoundary(int index, string parameter)
    {
        var text = Text;

        if (index < 0 || index > text.Length)
        {
            throw new ArgumentOutOfRangeException(parameter, index, "The index is outside the text.");
        }

        if (index > 0 && index < text.Length && char.IsLowSurrogate(text[index]))
        {
            throw new ArgumentOutOfRangeException(parameter, index, "The index falls inside a surrogate pair.");
        }
    }

    private ChangeId NextChangeId() =>
        LastSequence < long.MaxValue
            ? new(Id, ++LastSequence)
            : throw new InvalidOperationException("This replica's change numbers are exhausted.");

    private TextChange Commit(ChangeBody body)
    {
        var held = new HeldChange(ChangeCodec.Encode(body), body);

        Hold(held);

        return held.Change;
    }

    private void Hold(HeldChange change)
    {
        _held.Add(change.Body.Id, change.Change);
        _version = null;

        // The clock counts characters held but not yet applied too: a replica reloaded from an older state of its own
        // must not issue an identity that one of its own waiting changes already carries.
        foreach (var created in change.Body.Created())
        {
            Clock = Math.Max(Clock, created.Clock);
        }

        var ready = new Queue<HeldChange>();

        ready.Enqueue(change);

        while (ready.TryDequeue(out var next))
        {
            if (next.Body.FirstMissing(_document.Elements) is { } missing)
            {
                Wait(next, missing);

                continue;
            }

            _waiting.Remove(next.Body.Id);
            Integrate(next, ready);
        }
    }

    private void Wait(HeldChange change, ElementId missing)
    {
        _waiting[change.Body.Id] = change;

        if (!_waitingOn.TryGetValue(missing, out var waiters))
        {
            _waitingOn[missing] = waiters = [];
        }

        waiters.Add(change);
    }

    private void Integrate(HeldChange change, Queue<HeldChange> ready)
    {
        _applied.Add(change);
        change.Body.ApplyTo(_document);

        foreach (var created in change.Body.Created())
        {
            if (_waitingOn.Remove(created, out var waiters))
            {
                waiters.ForEach(ready.Enqueue);
            }
        }
    }

    private ChangeAdmission? Unplaceable(ChangeBody body)
    {
        if (body.FirstMissing(_document.Elements) is not null)
        {
            return ChangeAdmission.MissingDependency;
        }

        // Measured from the first new identity, so a change that runs ahead by exactly the allowance is still admitted.
        return body is InsertBody insert && insert.Clock - Clock > ITextReplica.IdentityAllowance
            ? ChangeAdmission.ImplausibleIdentity
            : null;
    }

    private bool CollidesWithHeldCharacters(ChangeBody body) =>
        body is InsertBody insert
        && (insert.Elements().Any(_document.Elements.ContainsKey)
            || _waiting.Values.Any(waiting => waiting.Body is InsertBody other && other.Overlaps(insert)));

    private bool HasDependents(HeldChange withdrawn)
    {
        var created = withdrawn.Body.Created().ToList();

        return created.Count > 0
            && _applied.Concat(_waiting.Values).Any(other => !ReferenceEquals(other, withdrawn) && created.Exists(other.Body.DependsOn));
    }

    private sealed record HeldChange(TextChange Change, ChangeBody Body);
}
