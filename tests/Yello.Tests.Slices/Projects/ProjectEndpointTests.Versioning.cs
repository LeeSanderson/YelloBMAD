using System.Net;
using Xunit;
using Yello.Contracts;
using Yello.Contracts.Projects;
using Yello.Tests.Shared;

namespace Yello.Tests.Slices.Projects;

/// <summary>
/// A version the Host does not serve is the unmatched path: the same <c>404 not-available</c> bytes as a Space boundary
/// refusal, with nothing recorded, never a new status or problem type for "no such version".
/// </summary>
/// <remarks>
/// <para>
/// <b>Beside the method-table case</b>, which already holds the fallback for an unmapped method; a partial of this class,
/// so no new engine or database.
/// </para>
/// <para>
/// <b>Paths are written here, not built from the contract</b>: an unserved version has no contract constant, and the test's
/// own literal is an independent oracle of the wire path.
/// </para>
/// <para>
/// <b>Seed constraints:</b> none written here. The Account, its Personal Space and Owner Membership come from the product's
/// registration (<c>UX_Account_NormalizedEmailAddress</c> holds with a random address; every foreign key is the product's),
/// and the one Project is created over the wire. The boundary anchor names a random Space id that exists nowhere.
/// </para>
/// </remarks>
public sealed partial class ProjectEndpointTests
{
    private const string ServedPrefix = "/api/v1/";

    /// <summary>
    /// A version segment the Host does not serve, and one that is no version at all.
    /// </summary>
    public static TheoryData<string> UnservedVersions => new() { "v2", "v0", "x" };

    /// <summary>
    /// The Space's own Project list under an unserved version answers the boundary's <c>404 not-available</c> byte for byte
    /// (status, content type, body and header names), anchored on the same path under <c>v1</c> answering <c>200</c>, and
    /// records no refusal for the Space.
    /// </summary>
    /// <param name="segment">The version segment sent in place of <c>v1</c>.</param>
    /// <returns>A task.</returns>
    [Theory]
    [MemberData(nameof(UnservedVersions))]
    [Trait("Priority", "P1")]
    [Trait("Requirement", "FR-37")]
    [Trait("Requirement", "AD-19")]
    [Trait("Requirement", "NFR-5")]
    public async Task An_unserved_version_answers_the_boundary_404_byte_for_byte_and_records_nothing(string segment)
    {
        var database = Available();
        Actor? owner = null;
        WireResponse? served = null;
        WireResponse? unserved = null;
        WireResponse? boundary = null;
        IReadOnlyList<string> refusals = [];

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            owner = await RegisterAsync(client, database);
            _ = IdOf(await CreateAsync(owner, "Versioned"));

            var path = ProjectRoutes.ListIn(owner.SpaceId);

            served = await owner.Session.GetAsync(path);
            unserved = await owner.Session.GetAsync(UnderVersion(path, segment));
            refusals = await RefusalKindsAsync(database, owner.AccountId, owner.SpaceId);
            boundary = await owner.Session.GetAsync(ProjectRoutes.ListIn(Guid.NewGuid()));
        });

        Assert.NotNull(served);
        Assert.NotNull(unserved);
        Assert.NotNull(boundary);

        // Anchors: the path is a real route under v1, and the boundary answers its own refusal.
        Assert.Equal(HttpStatusCode.OK, served.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, boundary.StatusCode);

        Assert.Equal(boundary.StatusCode, unserved.StatusCode);
        Assert.Equal(boundary.ContentType, unserved.ContentType);
        Assert.Equal(boundary.Body, unserved.Body);
        Assert.Equal(boundary.HeaderNames, unserved.HeaderNames);
        Assert.Equal(ProblemTypes.NotAvailable, Problem(unserved)?.Type);
        Assert.Empty(refusals);
    }

    /// <summary>
    /// Routing matches a literal segment in any letter case, so <c>/api/V1/…</c> reaches the <c>v1</c> route and answers what
    /// <c>/api/v1/…</c> answers. Recorded rather than refused: an upper-case version is <c>v1</c>, not an unserved one.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Requirement", "FR-37")]
    [Trait("Requirement", "AD-19")]
    public async Task An_upper_case_version_segment_is_routed_as_the_lower_case_version()
    {
        var database = Available();
        WireResponse? lower = null;
        WireResponse? upper = null;

        await fixture.Hosts.RunAsync(fixture.ConnectionString!, Configured, async client =>
        {
            var owner = await RegisterAsync(client, database);
            _ = IdOf(await CreateAsync(owner, "Cased"));

            var path = ProjectRoutes.ListIn(owner.SpaceId);

            lower = await owner.Session.GetAsync(path);
            upper = await owner.Session.GetAsync(UnderVersion(path, "V1"));
        });

        Assert.NotNull(lower);
        Assert.NotNull(upper);
        Assert.Equal(HttpStatusCode.OK, lower.StatusCode);
        Assert.Equal(lower.StatusCode, upper.StatusCode);
        Assert.Equal(lower.Body, upper.Body);
    }

    private static string UnderVersion(string path, string segment)
    {
        Assert.StartsWith(ServedPrefix, path, StringComparison.Ordinal);

        return $"/api/{segment}/" + path[ServedPrefix.Length..];
    }
}
