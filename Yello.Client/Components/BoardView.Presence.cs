using Yello.Client.Spaces;

namespace Yello.Client.Components;

/// <summary>
/// Who else has the Board's Tasks open: each card's count, and the open panel's people, named from the Space's candidates.
/// </summary>
/// <remarks>
/// A Membership the candidates do not hold - someone who joined after they were read - has them read again once, the first
/// time the open panel names it. Until they answer it is counted and not drawn: an id is never shown.
/// </remarks>
public sealed partial class BoardView
{
    // The Memberships the open panel has already re-read the candidates for, so each costs one read at most.
    private readonly HashSet<Guid> _presenceAsked = [];

    private IReadOnlyList<AssigneeChoice> PresentPeople(Guid taskId)
    {
        var others = Presence.OthersOn(taskId);

        return [.. Lists.Assignees.Where(candidate => others.Contains(candidate.MembershipId))];
    }

    // The panel is only drawn with someone else there; the count is everyone with it open, this person included.
    private int PanelPresenceCount(Guid taskId) => Presence.OthersOn(taskId) is { Count: > 0 } others ? others.Count + 1 : 0;

    private void PresenceChanged(object? sender, EventArgs args) => _ = InvokeAsync(PresenceChangedAsync);

    private async Task PresenceChangedAsync()
    {
        StateHasChanged();

        if (_columns is null || _openTaskId is not { } open)
        {
            return;
        }

        var unknown = Presence.OthersOn(open).Where(membershipId => !Lists.HoldsAssignee(membershipId) && _presenceAsked.Add(membershipId)).ToList();

        if (unknown.Count == 0)
        {
            return;
        }

        var generation = _generation;

        await Lists.RefreshAssigneesAsync(SpaceId, () => generation == _generation, ActiveSpace.Token);

        if (generation == _generation)
        {
            StateHasChanged();
        }
    }
}
