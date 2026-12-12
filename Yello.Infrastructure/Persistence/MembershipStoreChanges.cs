using Yello.Application.Memberships;
using Yello.Application.Tasks;

namespace Yello.Infrastructure.Persistence;

/// <summary>
/// What a Membership write tells once its unit of work commits: the Membership it changed, and the Tasks a removal or a
/// leave unassigned, for the open Boards.
/// </summary>
/// <remarks>
/// One parameter for both only to keep <see cref="MembershipStore"/> inside its dependency budget (S1200).
/// </remarks>
/// <param name="Memberships">Collects the committed change's <c>MembershipChanged</c>.</param>
/// <param name="Tasks">Collects the unassigned Tasks.</param>
internal sealed record MembershipStoreChanges(IMembershipChanges Memberships, ITaskChanges Tasks);
