using System.Globalization;
using Microsoft.AspNetCore.Components;
using Yello.Client.Spaces;

namespace Yello.Client.Components;

/// <summary>
/// Who else has the panel's Task open: the tab says it is here while the panel is open, the header shows the others, and
/// the count, once it has settled, is said politely.
/// </summary>
/// <remarks>
/// <para>
/// <b>Said once it settles, never per change.</b> A polite region queues what it is given rather than coalescing it, so a
/// sentence per arrival would still be speaking long after a burst of them had ended. Each change starts the wait again;
/// when it ends, the count is said only if it differs from the last one said or passed over. It names nobody.
/// </para>
/// <para>
/// <b>Never across a gap.</b> While the channel is down, and until the reconnect's snapshot is read, the count is not
/// known: nothing settles, and the comparison resumes from the last count that was.
/// </para>
/// <para>
/// <b>Never over the person's typing.</b> A count that settles while the person typed in the description - since the last
/// change, or in the moments before it - is passed over and becomes the one compared with, so it is never said late. The
/// header still shows it.
/// </para>
/// </remarks>
public sealed partial class TaskDetail
{
    private static readonly TimeSpan PresenceSettle = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan TypingWindow = TimeSpan.FromSeconds(2);

    private DescriptionEditor? _description;
    private IDisposable? _presencePurge;
    private CancellationTokenSource? _settling;
    private string? _presenceSaid;
    private int _presenceSayings;

    // When the panel opens it is just this person.
    private int _presenceShown = 1;
    private int _presenceBaseline = 1;
    private DateTimeOffset _presenceChangedAt;

    /// <summary>
    /// Gets or sets how many people have the Task open, this person included; zero when nobody else does.
    /// </summary>
    [Parameter]
    public int PresenceCount { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the count still stands: false from a lost connection until the reconnect's
    /// snapshot, while nothing settles and nothing is said.
    /// </summary>
    [Parameter]
    public bool PresenceKnown { get; set; } = true;

    /// <summary>
    /// Gets or sets the others the tab can name, in the Space's order.
    /// </summary>
    [Parameter]
    public IReadOnlyList<AssigneeChoice> PresencePeople { get; set; } = [];

    /// <inheritdoc />
    public void Dispose()
    {
        _presencePurge?.Dispose();
        _settling?.Cancel();
        _settling?.Dispose();
        _settling = null;
        Sync.Absent(Item.Id);
    }

    /// <inheritdoc />
    protected override void OnInitialized()
    {
        _presencePurge = ActiveSpace.RegisterPurge(PurgePresence);
        Sync.Present(Item.Id);
    }

    /// <summary>
    /// A change in who is here starts the wait for the count to settle again.
    /// </summary>
    private void PresenceChanged()
    {
        // A count the gap emptied is not news: "Only you here" is never said because a reconnect was slow.
        if (!PresenceKnown)
        {
            StopSettling();
            return;
        }

        var count = Math.Max(PresenceCount, 1);

        if (count == _presenceShown)
        {
            return;
        }

        _presenceShown = count;
        _presenceChangedAt = TimeProvider.System.GetUtcNow();
        StopSettling();

        var settling = CancellationTokenSource.CreateLinkedTokenSource(ActiveSpace.Token);

        _settling = settling;
        _ = SettleAsync(settling.Token);
    }

    private async Task SettleAsync(CancellationToken settling)
    {
        try
        {
            await Task.Delay(PresenceSettle, settling);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        await InvokeAsync(() =>
        {
            if (settling.IsCancellationRequested || _presenceShown == _presenceBaseline)
            {
                return;
            }

            var typing = _description?.LastInputAt is { } typed && typed >= _presenceChangedAt - TypingWindow;

            _presenceBaseline = _presenceShown;

            if (!typing)
            {
                _presenceSaid = _presenceShown == 1
                    ? Localizer["PresenceAnnouncementOne"]
                    : string.Format(CultureInfo.CurrentCulture, Localizer["PresenceAnnouncementMany"], _presenceShown);
                _presenceSayings++;
                StateHasChanged();
            }
        });
    }

    private void StopSettling()
    {
        if (_settling is { } settling)
        {
            _settling = null;
            settling.Cancel();
            settling.Dispose();
        }
    }

    // The Space is being left: nothing about who was here in it is said, or kept to be said.
    private void PurgePresence()
    {
        StopSettling();
        _presenceSaid = null;
        _presenceSayings++;
    }
}
