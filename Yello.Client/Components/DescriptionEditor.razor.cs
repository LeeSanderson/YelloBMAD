using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Yello.Client.Components;

/// <summary>
/// A Task's description in the detail panel: a textarea over the panel's <see cref="DescriptionSession"/> for a Role that
/// may edit it, or the text for one that may not.
/// </summary>
/// <remarks>
/// <para>
/// <b>The field and the replica never disagree.</b> The field is read and written only through an in-process module, so
/// each step is synchronous: a keystroke is recorded by comparing the field with the text last written to it, and before
/// anything else changes the replica - another editor's change, an answer's missing changes, a withdrawal - whatever the
/// field holds that was not yet recorded is recorded first, the change is applied, and the field is written back with the
/// caret mapped through it. No input can land in between.
/// </para>
/// <para>
/// <b>Typing renders without .NET.</b> The browser paints a keystroke; it is recorded after that frame, and nothing
/// re-renders the component for it.
/// </para>
/// <para>
/// <b>Batched, never one frame per keystroke.</b> Pending changes go once the oldest has waited <see cref="FlushWindow"/>
/// with no batch out, and as soon as the batch out is answered; blur, Esc and close send at once. One batch is out at a
/// time.
/// </para>
/// </remarks>
public sealed partial class DescriptionEditor : IAsyncDisposable
{
    private static readonly TimeSpan FlushWindow = TimeSpan.FromMilliseconds(50);

    private readonly string _id = Guid.NewGuid().ToString("N");

    // A field name no browser's autofill would match to a saved value: random per panel.
    private readonly string _fieldName = Guid.NewGuid().ToString("N");

    private ElementReference _heading;
    private ElementReference _editor;
    private DescriptionSession? _session;
    private bool _loaded;
    private bool _disposed;
    private bool _windowOpen;
    private bool _attached;

    // What the field showed when it was last written or recorded: the text a keystroke is compared with.
    private string _written = string.Empty;
    private IJSInProcessObjectReference? _field;
    private DotNetObjectReference<DescriptionEditor>? _self;

    /// <summary>
    /// Gets or sets the Space the Task is in.
    /// </summary>
    [Parameter]
    [EditorRequired]
    public Guid SpaceId { get; set; }

    /// <summary>
    /// Gets or sets the Task whose description this is.
    /// </summary>
    [Parameter]
    [EditorRequired]
    public Guid TaskId { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the Role held may edit the description; otherwise it renders as text.
    /// </summary>
    [Parameter]
    public bool CanEdit { get; set; }

    /// <summary>
    /// Gets or sets what is raised when an Esc in the editor has been taken to leave it, so the panel does not also close.
    /// </summary>
    [Parameter]
    public EventCallback OnEscape { get; set; }

    /// <summary>
    /// When the person last typed in the field, or <c>null</c> when they have not: the panel says nothing about Presence
    /// over their typing.
    /// </summary>
    public DateTimeOffset? LastInputAt { get; private set; }

    private string HeadingId => "task-detail-description-" + _id;

    private string Shown => _session?.Replica?.Text ?? _session?.ReadText ?? string.Empty;

    private bool Editing => CanEdit && _session is { Replica: not null, Deleted: false };

    private bool Deleted => _session is { Deleted: true };

    /// <summary>
    /// The field changed under the person's hands: records what it now holds. Called by the module after the frame that
    /// painted the change.
    /// </summary>
    [JSInvokable]
    public void Absorb()
    {
        if (_disposed || !Editing)
        {
            return;
        }

        LastInputAt = TimeProvider.System.GetUtcNow();
        Record();
        Schedule();
    }

    /// <summary>
    /// An Esc in the editor: taken to leave it for the region's heading, sending what is pending. Called by the module
    /// before the panel's own Esc handler runs.
    /// </summary>
    [JSInvokable]
    public void Escape() => _ = EscapeAsync();

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        if (Editing)
        {
            Record();
        }

        _disposed = true;

        // Closing the panel sends what is pending, as blur and Esc do, including what was typed while a batch was out.
        if (CanEdit && _session is not null)
        {
            await _session.DrainAsync(ActiveSpace.Token);
        }

        _session?.Leave();
        Detach();
        _self?.Dispose();

        if (_field is not null)
        {
            await QuietlyAsync(() => _field.DisposeAsync().AsTask());
        }
    }

    /// <inheritdoc />
    protected override async Task OnInitializedAsync()
    {
        _session = new DescriptionSession(Http, Merge, Sync, SpaceId, TaskId);

        await _session.LoadAsync(CanEdit, ArrivedAsync, DeletedAsync, ActiveSpace.Token);

        _loaded = true;
    }

    /// <inheritdoc />
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!Editing)
        {
            _attached = false;

            return;
        }

        if (_attached)
        {
            return;
        }

        await QuietlyAsync(async () => _field ??= await JS.InvokeAsync<IJSInProcessObjectReference>("import", "./js/description-editor.js"));

        if (_field is null || _disposed || !Editing)
        {
            return;
        }

        _self ??= DotNetObjectReference.Create(this);
        _written = Shown;
        _attached = true;
        Call(field => field.InvokeVoid("attach", _editor, _self, _written));
    }

    /// <summary>
    /// Another editor's committed changes: applied between reading the field and writing it back.
    /// </summary>
    private Task ArrivedAsync(Yello.Contracts.Sync.ArrivedFrame arrived) =>
        InvokeAsync(() =>
        {
            if (!_disposed && _session is not null)
            {
                Around(() => _session.ApplyArrived(arrived));
            }
        });

    /// <summary>
    /// The Task was deleted while it was being edited: what the field holds is kept in the replica, and the region states
    /// the deletion over the text.
    /// </summary>
    private Task DeletedAsync() =>
        InvokeAsync(() =>
        {
            if (_disposed)
            {
                return;
            }

            if (_attached)
            {
                Record();
            }

            Detach();
            StateHasChanged();
        });

    private async Task EscapeAsync()
    {
        // First, before anything is awaited: the panel's own Esc handler runs next and must see this one was taken.
        await OnEscape.InvokeAsync();
        await QuietlyAsync(() => _heading.FocusAsync().AsTask());
        await FlushAsync();
    }

    /// <summary>
    /// Opens the flush window if nothing is out and none is open: the oldest pending change then waits it out.
    /// </summary>
    private void Schedule()
    {
        if (_disposed || _windowOpen || _session is not { HasPending: true, InFlight: false })
        {
            return;
        }

        _windowOpen = true;
        _ = FlushAfterWindowAsync();
    }

    private async Task FlushAfterWindowAsync()
    {
        try
        {
            await Task.Delay(FlushWindow, ActiveSpace.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        finally
        {
            _windowOpen = false;
        }

        await InvokeAsync(FlushAsync);
    }

    /// <summary>
    /// Sends what is pending, one batch at a time, each as soon as the one before is answered. A batch that gets no answer
    /// stays pending and goes with the next flush; nothing new is said here.
    /// </summary>
    private async Task FlushAsync()
    {
        if (_disposed || !Editing)
        {
            return;
        }

        Record();

        // A batch is out: what is pending goes the moment it is answered.
        if (_session is not { HasPending: true, InFlight: false } session)
        {
            return;
        }

        if (await session.SendAsync(ActiveSpace.Token) is not { } batch || _disposed || session.Deleted)
        {
            return;
        }

        Around(() => session.Settle(batch));

        await FlushAsync();
    }

    /// <summary>
    /// Records what the field holds that the replica has not: compared with the text last written there. A change the
    /// replica cannot take (an unpaired surrogate mid-composition, a replica out of identities) is dropped, and the field is
    /// written back to the replica's text.
    /// </summary>
    private void Record()
    {
        if (!_attached || _session?.Replica is not { } replica)
        {
            return;
        }

        // An unpaired surrogate is never read: the field goes back to what it last showed.
        if (ReadValue() is not { } value)
        {
            Write(_written, _written);
            return;
        }

        if (string.Equals(value, _written, StringComparison.Ordinal))
        {
            return;
        }

        try
        {
            _session.Record(_written, value);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            // See above: the field is written back below.
        }

        var recorded = replica.Text;

        if (!string.Equals(recorded, value, StringComparison.Ordinal))
        {
            Write(value, recorded);
        }

        _written = recorded;
    }

    /// <summary>
    /// Runs a change to the replica that does not come from the field: the field's own edits are recorded first, and the
    /// field is written back afterwards with the caret mapped through the change.
    /// </summary>
    private void Around(Action change)
    {
        Record();

        var before = _written;

        change();

        var after = _session?.Replica?.Text ?? before;

        if (_attached && !string.Equals(after, before, StringComparison.Ordinal))
        {
            Write(before, after);
            _written = after;
        }

        Schedule();
    }

    /// <summary>
    /// Writes <paramref name="after"/> into the field, which shows <paramref name="before"/>, with the selection mapped from
    /// one to the other.
    /// </summary>
    private void Write(string before, string after)
    {
        var selection = ReadSelection() is [var start, var end] ? (start, end) : (after.Length, after.Length);

        Call(field => field.InvokeVoid("write", _editor, after, TextDiff.Map(before, after, selection.Item1), TextDiff.Map(before, after, selection.Item2)));
    }

    private string? ReadValue()
    {
        string? value = null;

        Call(field => value = field.Invoke<string>("valueOf", _editor));

        return value;
    }

    private int[]? ReadSelection()
    {
        int[]? selection = null;

        Call(field => selection = field.Invoke<int[]>("selectionOf", _editor));

        return selection;
    }

    private void Detach()
    {
        if (_attached)
        {
            _attached = false;
            Call(field => field.InvokeVoid("detach", _editor));
        }
    }

    /// <summary>
    /// A synchronous call into the field module. A module that cannot load, or a page that is going, leaves the field as the
    /// browser has it.
    /// </summary>
    private void Call(Action<IJSInProcessObjectReference> invocation)
    {
        if (_field is null)
        {
            return;
        }

        try
        {
            invocation(_field);
        }
        catch (Exception exception) when (exception is JSException or JSDisconnectedException or InvalidOperationException)
        {
            // See above.
        }
    }

    private static async Task QuietlyAsync(Func<Task> call)
    {
        try
        {
            await call();
        }
        catch (Exception exception) when (exception is JSException or JSDisconnectedException or InvalidOperationException or OperationCanceledException)
        {
            // A page that is going.
        }
    }
}
