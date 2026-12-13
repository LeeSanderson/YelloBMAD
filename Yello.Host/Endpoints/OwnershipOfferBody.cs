using System.Text.Json;

namespace Yello.Host.Endpoints;

/// <summary>
/// Reads an ownership offer's body as a document: <c>{ membershipId }</c>.
/// </summary>
internal static class OwnershipOfferBody
{
    private const string MembershipMember = "membershipId";

    /// <summary>
    /// The members the body is read for.
    /// </summary>
    internal static IReadOnlyList<string> AcceptedMembers { get; } = [MembershipMember];

    /// <summary>
    /// The members the body must name.
    /// </summary>
    internal static IReadOnlyList<string> RequiredMembers { get; } = [MembershipMember];

    /// <summary>
    /// The Membership the body names, or <c>null</c> when it is not an object naming one by a Guid.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">The request's cancellation token.</param>
    /// <returns>The Membership, or <c>null</c>.</returns>
    internal static async Task<Guid?> ReadRecipientAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (!request.HasJsonContentType())
        {
            return null;
        }

        try
        {
            using var document = await JsonDocument.ParseAsync(request.Body, default, cancellationToken).ConfigureAwait(false);

            if (document.RootElement is not { ValueKind: JsonValueKind.Object } root || !root.TryGetProperty(MembershipMember, out var member))
            {
                return null;
            }

            return member.ValueKind == JsonValueKind.String && member.TryGetGuid(out var membershipId) ? membershipId : null;
        }
        catch (JsonException)
        {
            return null;
        }
        catch (BadHttpRequestException)
        {
            return null;
        }
    }
}
