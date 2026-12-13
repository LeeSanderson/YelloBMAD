using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;
using Yello.Contracts;
using Yello.Contracts.Boards;
using Yello.Contracts.Invitations;
using Yello.Contracts.Labels;
using Yello.Contracts.Lists;
using Yello.Contracts.Memberships;
using Yello.Contracts.Projects;
using Yello.Contracts.Spaces;
using Yello.Domain;
using Yello.Domain.Memberships;
using Yello.Tests.Shared;

namespace Yello.Tests.Isolation;

/// <summary>
/// The Role-matrix parity sweep: every Space-scoped route the real Host maps, crossed with every Role, on both HTTP surfaces,
/// with the expected answer read from the matrix. Rows are generated, never listed, so a new route gets its cells without
/// anyone writing one.
/// </summary>
/// <remarks>
/// <para>
/// <b>Nothing is destroyed.</b> An allowed cell names ids that match nothing in the Space (the in-Space not-found) and sends
/// <c>{}</c> (the route's own <c>400</c>). The routes that would still act with no target and no body are named in
/// <see cref="CitedMutations"/>; their allowed cells are not sent, and each cites the active row that proves them.
/// </para>
/// <para>
/// <b>What is compared.</b> Status, problem <c>type</c>, body bytes with the <c>traceId</c> removed, and the refusal rows each
/// request added (kind and capability). Headers are not compared, so the Role header's presence on a refusal is not proven
/// here.
/// </para>
/// <para>
/// <b>One world per Role row</b> on the class's one database and Host: four Accounts joined through the product. The
/// not-found floor holds about half the cells at 50 ms, so a row takes seconds, not minutes.
/// </para>
/// </remarks>
[Trait("Suite", "Isolation")]
[Trait("Priority", "P0")]
[Trait("Requirement", "FR-35")]
[Trait("Requirement", "FR-16")]
[Trait("Requirement", "AD-4")]
[Trait("Requirement", "C-6")]
[Trait("Requirement", "NFR-1")]
[Trait("Requirement", "NFR-7")]
public sealed class SurfaceParityTests(IsolationWorldFixture fixture) : IClassFixture<IsolationWorldFixture>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static readonly Regex RouteParameter = new(@"\{(?<name>[^}:]+)(?::[^}]*)?\}", RegexOptions.None, TimeSpan.FromSeconds(1));

    private static readonly Regex TraceId = new(@"""traceId""\s*:\s*""[^""]*""\s*,?", RegexOptions.None, TimeSpan.FromSeconds(1));

    /// <summary>
    /// The Space-scoped routes that would still act with no target id and no body, each with why and the active isolation
    /// row that covers its allowed answer. Their allowed cells are never sent.
    /// </summary>
    private static readonly Dictionary<(string Method, string Pattern), (string Reason, string CitedRow)> CitedMutations = new()
    {
        [("DELETE", SpaceRoutes.Active)] = ("deletes the Space; it takes no target id and no body", "ISO-DELETE-SPACE-OWN"),
        [("DELETE", MembershipRoutes.Own)] = ("ends the caller's own Membership; it takes no target id and no body", "ISO-LEAVE-VIEWER"),
    };

    /// <summary>
    /// The four Roles, one sweep row each.
    /// </summary>
    public static TheoryData<Role> Roles => new(Enum.GetValues<Role>());

    /// <summary>
    /// For one Role, every Space-scoped route answers the Session and the Token alike - status, problem type, body and the
    /// refusal it records - and as the matrix decides: a denied cell is <c>403 insufficient-role</c> naming the route's
    /// capability, an allowed one is neither <c>401</c>, <c>403</c> nor a refusal. A narrowing answers the Token as no
    /// credential, byte for byte.
    /// </summary>
    /// <param name="role">The Role swept.</param>
    /// <returns>A task.</returns>
    [Theory]
    [MemberData(nameof(Roles))]
    public async Task Every_Space_scoped_route_answers_the_Role_identically_on_both_surfaces_as_the_matrix_decides(Role role)
    {
        var world = fixture.World;
        var parity = await IsolationCases.ParityWorldAsync(world);
        var actor = parity.ByRole[role];
        var routes = await SweptRoutesAsync();
        var cursor = await world.Host.LogCursorAsync();
        var cells = new List<ParityCell>();

        foreach (var route in routes)
        {
            cells.Add(await CellAsync(world, parity.SpaceId, actor, role, route));
        }

        AssertTheSweepIsNotVacuous(role, routes, cells);

        Assert.True(cells.TrueForAll(cell => cell.Failures.Count == 0), string.Join(Environment.NewLine, cells.SelectMany(cell => cell.Failures)));

        await CaseRun.AssertLogSliceHoldsNoSecretAsync(world, cursor, refusedSpace: null);
    }

    /// <summary>
    /// For one Role, every non-2xx answer the Token surface gets anywhere in the Space is <c>application/problem+json</c>
    /// with a <c>type</c> from <see cref="ProblemTypes"/>: a script never parses prose.
    /// </summary>
    /// <param name="role">The Role swept.</param>
    /// <returns>A task.</returns>
    [Theory]
    [MemberData(nameof(Roles))]
    [Trait("Requirement", "NFR-5")]
    public async Task Every_non_2xx_answer_to_a_Token_carries_a_catalogued_problem_type(Role role)
    {
        var world = fixture.World;
        var parity = await IsolationCases.ParityWorldAsync(world);
        var actor = parity.ByRole[role];
        var failures = new List<string>();
        var answered = 0;

        foreach (var route in await SweptRoutesAsync())
        {
            if (CitedMutations.ContainsKey((route.Method, route.Pattern)))
            {
                continue;
            }

            var method = new HttpMethod(route.Method);
            var path = Concrete(route.Pattern, parity.SpaceId);
            var answer = await actor.SendAsync(IsolationSurface.ApiToken, method, path, BodyFor(method), headers: null);

            answered += answer.StatusCode >= HttpStatusCode.MultipleChoices ? 1 : 0;
            failures.AddRange(ProblemTypeGate($"{role} {route.Method} {route.Pattern}", answer));
        }

        // Vacuity guard: the gate judged real refusals, at least the not-found of every id-bearing route.
        Assert.True(answered > 0, "No non-2xx answer reached the gate.");
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    /// <summary>
    /// A Token bound to one Space of an Account that owns two reads every list in that Space, and no answer carries an id,
    /// name or address from the other Space.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "AD-24")]
    public async Task No_list_answered_to_a_Token_carries_an_identity_of_the_same_Accounts_other_Space()
    {
        var world = fixture.World;
        var enumeration = await IsolationCases.EnumerationWorldAsync(world);
        var (first, second) = (enumeration.First, enumeration.Second);
        var reader = first.Actor;
        var cursor = await world.Host.LogCursorAsync();

        var board = await reader.SendAsync(IsolationSurface.ApiToken, HttpMethod.Get, BoardRoutes.BoardOf(first.SpaceId, first.ProjectId));

        Assert.True(board.StatusCode == HttpStatusCode.OK, $"The anchor Board read: {board.StatusCode} {board.Body}");

        string[] lists =
        [
            ProjectRoutes.ListIn(first.SpaceId),
            BoardRoutes.BoardOf(first.SpaceId, first.ProjectId),
            BoardRoutes.ColumnOf(first.SpaceId, first.ProjectId, FirstColumnOf(board.Body)),
            ListRoutes.ListOf(first.SpaceId, first.ProjectId, new ListQuery(ListSorts.Status, [], [], null, null, false)),
            SpaceRoutes.StatusesOf(first.SpaceId),
            LabelRoutes.LabelsOf(first.SpaceId),
            AssigneeRoutes.ListOf(first.SpaceId),
            MembershipRoutes.MembershipsOf(first.SpaceId),
            InvitationRoutes.InvitationsOf(first.SpaceId),
            OwnershipOfferRoutes.PendingOf(first.SpaceId),
            OwnershipOfferRoutes.MineOf(first.SpaceId),
            OwnershipOfferRoutes.DeclinedOf(first.SpaceId),
        ];

        string[] foreign =
        [
            second.SpaceId.ToString("D"),
            second.Actor.SpaceName,
            second.ProjectId.ToString("D"),
            second.LabelId.ToString("D"),
            .. second.TaskIds.Select(id => id.ToString("D")),
            .. enumeration.SecondIdentities,
        ];

        var answered = new List<string>();

        foreach (var path in lists)
        {
            var answer = await reader.SendAsync(IsolationSurface.ApiToken, HttpMethod.Get, path);

            // Anchor: every list is served in the Token's own Space, so an absence below is about content. The offer
            // reads answer 204 when no offer of theirs applies to the caller, which is the Owner's case for two of them.
            Assert.True(answer.StatusCode is HttpStatusCode.OK or HttpStatusCode.NoContent, $"{path}: {answer.StatusCode} {answer.Body}");
            Assert.All(foreign, identity => Assert.DoesNotContain(identity, answer.Body, StringComparison.OrdinalIgnoreCase));
            answered.Add(answer.Body);
        }

        // Anchor: the first Space's own Invitation, Member and offer are in what was read, so the second Space's
        // equivalents could have appeared in the same lists.
        Assert.All(enumeration.FirstIdentities, identity => Assert.Contains(answered, body => body.Contains(identity, StringComparison.OrdinalIgnoreCase)));

        await CaseRun.AssertLogSliceHoldsNoSecretAsync(world, cursor, refusedSpace: null);
    }

    private static async Task<IReadOnlyList<HostEndpoint>> SweptRoutesAsync() =>
        [.. (await HostRouteTable.ReadEndpointsAsync())
            .Where(endpoint => endpoint.SpaceScoped && endpoint.Method != HttpMethod.Connect.Method)
            .DistinctBy(endpoint => (endpoint.Method, endpoint.Pattern))];

    private static async Task<ParityCell> CellAsync(IsolationWorld world, Guid spaceId, ProductActor actor, Role role, HostEndpoint route)
    {
        var label = $"{role} {route.Method} {route.Pattern}";

        if (route.Capability is not { } capability)
        {
            return new ParityCell(route, Refused: false, [$"{label}: declares no capability, so the matrix has no answer for it"]);
        }

        var refused = RoleCapabilityMatrix.Decide(role, capability) == CapabilityDecision.Denied;

        if (!refused && CitedMutations.TryGetValue((route.Method, route.Pattern), out var cited))
        {
            var covered = IsolationCases.All.Any(@case => @case.Id == cited.CitedRow && @case.PendingUntil is null);

            return new ParityCell(route, Refused: false, covered ? [] : [$"{label}: not sent ({cited.Reason}) and cites {cited.CitedRow}, which is not an active row"]);
        }

        var method = new HttpMethod(route.Method);
        var path = Concrete(route.Pattern, spaceId);
        var before = await world.Database.RefusalsAsync(actor.AccountId, spaceId);
        var session = await actor.SendAsync(IsolationSurface.Session, method, path, BodyFor(method), headers: null);
        var between = await world.Database.RefusalsAsync(actor.AccountId, spaceId);
        var token = await actor.SendAsync(IsolationSurface.ApiToken, method, path, BodyFor(method), headers: null);
        var after = await world.Database.RefusalsAsync(actor.AccountId, spaceId);

        var sessionRefusals = between.Skip(before.Count).ToList();
        var tokenRefusals = after.Skip(between.Count).ToList();
        var failures = AgainstTheMatrix(label, session, sessionRefusals, refused, capability).ToList();
        failures.AddRange(NonDestructive(label, method, session));
        failures.AddRange(ApiNarrowings.Names(route.Method, route.Pattern)
            ? await AgainstNoCredentialAsync(world, label, method, path, token, tokenRefusals)
            : Agreement(label, session, token, sessionRefusals, tokenRefusals));

        return new ParityCell(route, refused, failures);
    }

    private static IEnumerable<string> AgainstTheMatrix(string label, WireResponse answer, IReadOnlyList<(string Kind, string Capability)> recorded, bool refused, Capability capability)
    {
        if (refused)
        {
            var problem = ProblemOf(answer);

            if (answer.StatusCode != HttpStatusCode.Forbidden || problem?.Type != ProblemTypes.InsufficientRole || problem.Capability != StableCode.Of(capability))
            {
                yield return $"{label}: the matrix denies it, but the Session got {answer.StatusCode} {answer.Body}";
            }

            if (recorded.Count != 1 || recorded[0] != (IsolationCases.InsufficientRole, capability.ToString()))
            {
                yield return $"{label}: a denied cell records exactly one InsufficientRole refusal for {capability}; recorded {Describe(recorded)}";
            }
        }
        else if (answer.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden || recorded.Count != 0)
        {
            yield return $"{label}: the matrix allows it, but the Session got {answer.StatusCode} and recorded {Describe(recorded)}";
        }
        else
        {
            // Allowed and answered without a refusal: the in-Space not-found, the route's own 400, or a read.
        }
    }

    // Both surfaces crashing alike would agree byte for byte, and the unexpected-failure type is catalogued, so a 5xx is
    // refused here rather than passed as parity. A write that succeeds on a random id or {} acted on the sweep's own world.
    private static IEnumerable<string> NonDestructive(string label, HttpMethod method, WireResponse answer)
    {
        if (answer.StatusCode >= HttpStatusCode.InternalServerError)
        {
            yield return $"{label}: the Session got a server failure {answer.StatusCode} {answer.Body}";
        }

        if (method != HttpMethod.Get && answer.StatusCode < HttpStatusCode.MultipleChoices)
        {
            yield return $"{label}: a write succeeded ({answer.StatusCode}) on a target that matches nothing; name it in {nameof(CitedMutations)} with a citation";
        }
    }

    private static IEnumerable<string> Agreement(
        string label,
        WireResponse session,
        WireResponse token,
        IReadOnlyList<(string Kind, string Capability)> sessionRefusals,
        IReadOnlyList<(string Kind, string Capability)> tokenRefusals)
    {
        if (session.StatusCode != token.StatusCode
            || ProblemOf(session)?.Type != ProblemOf(token)?.Type
            || !string.Equals(Comparable(session.Body), Comparable(token.Body), StringComparison.Ordinal))
        {
            yield return $"{label}: Session {session.StatusCode} {session.Body} / ApiToken {token.StatusCode} {token.Body}";
        }

        if (!sessionRefusals.SequenceEqual(tokenRefusals))
        {
            yield return $"{label}: Session recorded {Describe(sessionRefusals)}, ApiToken recorded {Describe(tokenRefusals)}";
        }
    }

    private static async Task<IEnumerable<string>> AgainstNoCredentialAsync(
        IsolationWorld world,
        string label,
        HttpMethod method,
        string path,
        WireResponse token,
        IReadOnlyList<(string Kind, string Capability)> tokenRefusals)
    {
        var anchor = await world.SendWithoutCredentialAsync(method, path);

        var asNoCredential = token.StatusCode == HttpStatusCode.Unauthorized && token.Body == anchor.Body && token.ContentType == anchor.ContentType;

        return asNoCredential && tokenRefusals.Count == 0
            ? []
            : [$"{label}: a narrowing answers the Token as no credential; it got {token.StatusCode} {token.Body}, recorded {Describe(tokenRefusals)}"];
    }

    private static IEnumerable<string> ProblemTypeGate(string label, WireResponse answer)
    {
        if (answer.StatusCode < HttpStatusCode.MultipleChoices)
        {
            yield break;
        }

        var type = ProblemOf(answer)?.Type;

        if (answer.ContentType is null
            || !answer.ContentType.StartsWith("application/problem+json", StringComparison.OrdinalIgnoreCase)
            || type is null
            || !CataloguedProblemTypes.Contains(type))
        {
            yield return $"{label}: {answer.StatusCode} {answer.ContentType} type '{type}' is not a catalogued problem";
        }
    }

    private static void AssertTheSweepIsNotVacuous(Role role, IReadOnlyList<HostEndpoint> routes, IReadOnlyList<ParityCell> cells)
    {
        Assert.Contains(routes, route => route.Pattern == ProjectRoutes.List && route.Method == HttpMethod.Get.Method);
        Assert.Equal(routes.Count, cells.Count);

        if (role == Role.Owner)
        {
            var declared = routes.Where(route => route.Capability is not null).Select(route => route.Capability!.Value).Distinct();

            Assert.All(declared, capability => Assert.Contains(cells, cell => cell.Route.Capability == capability && !cell.Refused));
        }
        else
        {
            Assert.Contains(cells, cell => cell.Refused);
        }
    }

    private static string Concrete(string pattern, Guid spaceId) =>
        RouteParameter.Replace(pattern, match => match.Groups["name"].Value == SpaceRoutes.SpaceIdParameter ? spaceId.ToString("D") : Guid.NewGuid().ToString("D"));

    private static StringContent? BodyFor(HttpMethod method) =>
        method == HttpMethod.Get || method == HttpMethod.Delete ? null : new StringContent("{}", Encoding.UTF8, "application/json");

    private static string Comparable(string body) => TraceId.Replace(body, string.Empty);

    private static ProblemResponse? ProblemOf(WireResponse answer)
    {
        try
        {
            return answer.Body.StartsWith('{') ? JsonSerializer.Deserialize<ProblemResponse>(answer.Body, JsonOptions) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Describe(IReadOnlyList<(string Kind, string Capability)> refusals) =>
        refusals.Count == 0 ? "nothing" : string.Join(", ", refusals.Select(refusal => $"{refusal.Kind}/{refusal.Capability}"));

    private static Guid FirstColumnOf(string boardBody)
    {
        using var document = JsonDocument.Parse(boardBody);

        return document.RootElement.GetProperty("columns")[0].GetProperty("statusId").GetGuid();
    }

    private static HashSet<string> CataloguedProblemTypes { get; } =
        [.. typeof(ProblemTypes)
            .GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(property => property.PropertyType == typeof(string))
            .Select(property => property.GetValue(null))
            .OfType<string>()];

    /// <summary>
    /// One route's cell for one Role: whether the matrix denies it, and what disagreed.
    /// </summary>
    private sealed record ParityCell(HostEndpoint Route, bool Refused, IReadOnlyList<string> Failures);
}
