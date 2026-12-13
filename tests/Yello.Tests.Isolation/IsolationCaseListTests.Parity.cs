using System.Net;
using Xunit;
using Yello.Contracts.Projects;
using Yello.Contracts.Spaces;
using Yello.Contracts.Tasks;
using Yello.Tests.Shared;

namespace Yello.Tests.Isolation;

/// <summary>
/// The API's parity with the browser, read from data: the case list's two HTTP cells agree unless a named rule says why
/// not, the Session-only Space routes are exactly the declared narrowings, and a Token is admitted only inside its Space.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why beside the gap gates.</b> The surface-gap gate proves every row states every surface; it cannot tell a row that says
/// <c>Session: 200, ApiToken: 401</c> on the move, which is right, from the same row on a Project rename, which is a gap.
/// The report below makes that difference a rule with a name.
/// </para>
/// <para>
/// <b>No fixture.</b> The report reads data; the two route gates read the real Host's endpoint table in process.
/// </para>
/// </remarks>
public sealed partial class IsolationCaseListTests
{
    /// <summary>
    /// Every active row's Session and ApiToken cells state the same answer, unless the difference is one the rules name:
    /// a Token bound to another of the Account's Spaces, a declared narrowing, a route outside the Space API, or a cell
    /// that tests the Token's own binding.
    /// </summary>
    [Fact]
    [Trait("Requirement", "FR-35")]
    [Trait("Requirement", "SM-1")]
    public void Every_active_row_states_the_same_answer_on_both_HTTP_surfaces_unless_a_named_rule_says_why_not()
    {
        var active = IsolationCases.All.Where(@case => @case.PendingUntil is null).ToList();

        // Vacuity guards: the rows exist, and at least one is exempted by each rule, so a rule that stopped matching shows.
        Assert.NotEmpty(active);
        Assert.All(DisagreementRules, rule => Assert.Contains(active, @case => ExemptingRule(@case) == rule));

        var disagreements = SurfaceDisagreements(active);

        Assert.True(disagreements.Count == 0, string.Join(Environment.NewLine, disagreements));
    }

    /// <summary>
    /// The report's oracle: a synthetic row whose Token cell differs and one with no Token cell are both reported, and a
    /// difference a rule names is not.
    /// </summary>
    /// <param name="shape">Which synthetic row.</param>
    /// <param name="reported">Whether the report must name it.</param>
    [Theory]
    [InlineData("token-differs", true)]
    [InlineData("token-missing", true)]
    [InlineData("session-missing", true)]
    [InlineData("both-agree", false)]
    [InlineData("narrowing-no-credential", false)]
    [InlineData("account-route-no-credential", false)]
    [InlineData("token-bound-elsewhere", false)]
    [Trait("Requirement", "FR-35")]
    public void The_surface_disagreement_report_names_a_row_whose_Token_cell_differs_or_is_missing(string shape, bool reported)
    {
        var row = SyntheticParityRow(shape);

        var disagreements = SurfaceDisagreements([row]);

        Assert.Equal(reported ? 1 : 0, disagreements.Count);

        if (reported)
        {
            Assert.Contains(row.Id, disagreements[0], StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// The Space-scoped endpoints the real Host marks Session-only are exactly the declared narrowings, read from the
    /// Host's own endpoint data source so the internally mapped sync channel is seen too.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "FR-35")]
    public async Task The_Session_only_Space_scoped_endpoints_are_exactly_the_declared_narrowings()
    {
        var endpoints = await HostRouteTable.ReadEndpointsAsync();
        var sessionOnly = endpoints
            .Where(endpoint => endpoint.SpaceScoped && endpoint.SessionOnly)
            .Select(endpoint => $"{endpoint.Method} {endpoint.Pattern}")
            .Order(StringComparer.Ordinal)
            .ToList();

        // Vacuity guard: the marker is read at all - the move is known to carry it.
        Assert.Contains($"POST {TaskRoutes.Move}", sessionOnly);

        Assert.Equal(
            ApiNarrowings.All.Select(narrowing => $"{narrowing.Method} {narrowing.Pattern}").Order(StringComparer.Ordinal),
            sessionOnly);
        Assert.All(ApiNarrowings.All, narrowing => Assert.False(string.IsNullOrWhiteSpace(narrowing.Reason)));
    }

    /// <summary>
    /// Of the narrowings, only the move acts on a Project or a Task: the reading under which the move is "the single place
    /// the API is deliberately narrower" for Projects and Tasks.
    /// </summary>
    [Fact]
    [Trait("Requirement", "FR-35")]
    public void Of_the_narrowings_only_the_move_touches_a_Project_or_a_Task()
    {
        Assert.Equal(
            [$"POST {TaskRoutes.Move}"],
            ApiNarrowings.All.Where(narrowing => narrowing.TouchesProjectsOrTasks).Select(narrowing => $"{narrowing.Method} {narrowing.Pattern}"));
    }

    /// <summary>
    /// Every endpoint the real Host admits a Token on lives under <c>/api/v1/spaces/{spaceId}</c> with the Space as its
    /// first segment, and none carries an Account-scoped marker: no Token-reachable operation can list Spaces, Accounts or
    /// Memberships beyond the Token's Space by its shape.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    [Trait("Requirement", "FR-35")]
    [Trait("Requirement", "AD-24")]
    public async Task Every_endpoint_that_admits_a_Token_is_under_its_Space_and_carries_no_Account_scoped_marker()
    {
        var admitting = (await HostRouteTable.ReadEndpointsAsync()).Where(endpoint => endpoint.AdmitsTokens).ToList();

        // Vacuity guards: a route known to admit a Token is in the set, and the narrowed move is not.
        Assert.Contains(admitting, endpoint => endpoint.Pattern == ProjectRoutes.List && endpoint.Method == HttpMethod.Get.Method);
        Assert.DoesNotContain(admitting, endpoint => endpoint.Pattern == TaskRoutes.Move);

        Assert.Equal(
            [],
            admitting
                .Where(endpoint => !endpoint.Pattern.StartsWith(SpaceRoutes.Active, StringComparison.Ordinal) || endpoint.AccountScoped)
                .Select(endpoint => $"{endpoint.Method} {endpoint.Pattern}"));
    }

    /// <summary>
    /// The names of the rules that exempt a row's two HTTP cells from agreeing.
    /// </summary>
    private static readonly string[] DisagreementRules =
    [
        "token-bound-elsewhere",
        "narrowing",
        "outside-the-Space-API",
        "the-Token-itself",
    ];

    /// <summary>
    /// The rule that exempts <paramref name="case"/> from agreeing on both HTTP surfaces, or <c>null</c> when none does.
    /// </summary>
    /// <param name="case">The row.</param>
    /// <returns>The rule's name, or <c>null</c>.</returns>
    internal static string? ExemptingRule(IsolationCase @case)
    {
        if (!@case.Expectations.TryGetValue(IsolationSurface.ApiToken, out var token))
        {
            return null;
        }

        var noCredential = token is NoCredential;
        var spaceScoped = @case.Route.Contains("{spaceId", StringComparison.Ordinal);

        return (@case.Vector, noCredential, spaceScoped, token) switch
        {
            (IsolationVector.TokenOwnOtherSpace, _, _, _) => "token-bound-elsewhere",
            (_, true, true, _) when ApiNarrowings.Names(@case.Method.Method, @case.Route) => "narrowing",
            (_, true, false, _) => "outside-the-Space-API",
            (_, _, _, SameAsNonMember or IndistinguishableFromNonMember) => "the-Token-itself",
            _ => null,
        };
    }

    /// <summary>
    /// One line per row whose Session and ApiToken cells state different answers with no rule naming why, or that lacks
    /// either cell. Answers are compared by shape - the expectation's kind and its status, capability or problem type - not
    /// by the checks they run afterwards.
    /// </summary>
    /// <param name="cases">The rows.</param>
    /// <returns>The disagreements, described.</returns>
    internal static List<string> SurfaceDisagreements(IEnumerable<IsolationCase> cases)
    {
        var found = new List<string>();

        foreach (var @case in cases)
        {
            var hasSession = @case.Expectations.TryGetValue(IsolationSurface.Session, out var session);
            var hasToken = @case.Expectations.TryGetValue(IsolationSurface.ApiToken, out var token);

            if (!hasSession || !hasToken)
            {
                found.Add($"{@case.Id}: states {(hasSession ? "no ApiToken" : "no Session")} answer - a one-surface case is a gap");
            }
            else if (ShapeOf(session!) != ShapeOf(token!) && ExemptingRule(@case) is null)
            {
                found.Add($"{@case.Id}: Session expects '{ShapeOf(session!)}', ApiToken expects '{ShapeOf(token!)}', and no rule names why");
            }
            else
            {
                // Agreed, or a named rule covers the difference.
            }
        }

        return found;
    }

    /// <summary>
    /// What an expectation asserts, without the checks it runs afterwards.
    /// </summary>
    /// <param name="expectation">The expectation.</param>
    /// <returns>Its shape.</returns>
    internal static string ShapeOf(Expectation expectation) => expectation switch
    {
        Served served => $"Served {served.Status}",
        RoleRefused refused => $"RoleRefused {refused.Capability}",
        SameAsAnchor anchor => $"SameAsAnchor {anchor.Status} {anchor.ExpectedType}",
        _ => expectation.GetType().Name,
    };

    private static IsolationCase SyntheticParityRow(string shape)
    {
        var served = new Served(HttpStatusCode.OK, (_, _, _) => Task.CompletedTask, "synthetic");
        var cells = new Dictionary<IsolationSurface, Expectation> { [IsolationSurface.Sync] = new NoFrameReaches() };
        var (method, route, vector) = (HttpMethod.Patch, ProjectRoutes.Rename, IsolationVector.Write);

        switch (shape)
        {
            case "token-differs":
                (cells[IsolationSurface.Session], cells[IsolationSurface.ApiToken]) = (served, new RoleRefused("manage-projects"));
                break;
            case "token-missing":
                cells[IsolationSurface.Session] = served;
                break;
            case "session-missing":
                cells[IsolationSurface.ApiToken] = served;
                break;
            case "both-agree":
                (cells[IsolationSurface.Session], cells[IsolationSurface.ApiToken]) = (served, served with { Description = "the Token's own check" });
                break;
            case "narrowing-no-credential":
                (method, route) = (HttpMethod.Post, TaskRoutes.Move);
                (cells[IsolationSurface.Session], cells[IsolationSurface.ApiToken]) = (served, new NoCredential());
                break;
            case "account-route-no-credential":
                (method, route) = (HttpMethod.Get, SpaceRoutes.Directory);
                (cells[IsolationSurface.Session], cells[IsolationSurface.ApiToken]) = (served, new NoCredential());
                break;
            case "token-bound-elsewhere":
                vector = IsolationVector.TokenOwnOtherSpace;
                (cells[IsolationSurface.Session], cells[IsolationSurface.ApiToken]) = (served, new BoundaryNotFound());
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(shape), shape, "Not a synthetic row this oracle knows.");
        }

        return new IsolationCase(
            "ISO-SYNTHETIC-PARITY-" + shape.ToUpperInvariant(),
            "parity oracle",
            vector,
            method,
            route,
            _ => throw new InvalidOperationException("A synthetic row is never executed."),
            cells);
    }
}
