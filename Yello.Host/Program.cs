using System.Globalization;
using Microsoft.AspNetCore.Localization;
using Yello.Application.Accounts.AuthenticateAccount;
using Yello.Application.Accounts.DeleteAccount;
using Yello.Application.ApiTokens.IssueApiToken;
using Yello.Application.ApiTokens.ListApiTokens;
using Yello.Application.ApiTokens.RevokeApiToken;
using Yello.Application.Accounts.RegisterAccount;
using Yello.Application.Accounts.SignOut;
using Yello.Application.Invitations;
using Yello.Application.Invitations.AcceptInvitation;
using Yello.Application.Invitations.IssueInvitation;
using Yello.Application.Invitations.ListInvitations;
using Yello.Application.Invitations.RevokeInvitation;
using Yello.Application.Invitations.ViewInvitation;
using Yello.Application.Memberships;
using Yello.Application.Memberships.ChangeMembershipRole;
using Yello.Application.Memberships.LeaveSpace;
using Yello.Application.Memberships.ListAssignees;
using Yello.Application.Memberships.ListMemberships;
using Yello.Application.Memberships.ReadMembership;
using Yello.Application.Memberships.RemoveMembership;
using Yello.Application.Outbox;
using Yello.Application.Projects.CreateProject;
using Yello.Application.Projects.DeleteProject;
using Yello.Application.Projects.ListProjects;
using Yello.Application.Projects.RenameProject;
using Yello.Application.Boards.ViewBoard;
using Yello.Application.Boards.ViewBoardColumn;
using Yello.Application.Labels.DefineLabel;
using Yello.Application.Labels.DeleteLabel;
using Yello.Application.Labels.ListLabels;
using Yello.Application.Lists.ViewList;
using Yello.Application.Spaces.AcceptOwnershipOffer;
using Yello.Application.Spaces.CreateSpace;
using Yello.Application.Spaces.DeclineOwnershipOffer;
using Yello.Application.Spaces.DeleteSpace;
using Yello.Application.Spaces.ListSpaces;
using Yello.Application.Spaces.OfferOwnership;
using Yello.Application.Spaces.ReadDeclinedOwnershipOffer;
using Yello.Application.Spaces.ReadMyOwnershipOffer;
using Yello.Application.Spaces.ReadOwnershipOffer;
using Yello.Application.Spaces.RenameSpace;
using Yello.Application.Spaces.RevokeOwnershipOffer;
using Yello.Application.Statuses;
using Yello.Application.Statuses.AddProjectStatus;
using Yello.Application.Statuses.AddSpaceStatus;
using Yello.Application.Statuses.ListProjectStatuses;
using Yello.Application.Statuses.ListStatuses;
using Yello.Application.Statuses.PlaceProjectStatus;
using Yello.Application.Statuses.PlaceSpaceStatus;
using Yello.Application.Statuses.RemoveProjectStatus;
using Yello.Application.Statuses.RemoveSpaceStatus;
using Yello.Application.Statuses.RenameProjectStatus;
using Yello.Application.Statuses.RenameSpaceStatus;
using Yello.Application.Statuses.RestoreProjectStatus;
using Yello.Application.Tasks.AssignTask;
using Yello.Application.Tasks.BePresentOnTask;
using Yello.Application.Tasks.CreateTask;
using Yello.Application.Tasks.DeleteTask;
using Yello.Application.Tasks.EditTaskAttributes;
using Yello.Application.Tasks.EditTaskDescription;
using Yello.Application.Tasks.JoinTaskDescription;
using Yello.Application.Tasks.MoveTask;
using Yello.Application.Tasks.MoveStatusTasksToProject;
using Yello.Application.Tasks.MoveTaskToProject;
using Yello.Application.Tasks.ViewTask;
using Yello.Application.Tasks.ViewTaskDescription;
using Yello.Application.Tasks.ViewTaskDescriptionState;
using Yello.Contracts;
using Yello.Contracts.Accounts;
using Yello.Contracts.Localisation;
using Yello.Host;
using Yello.Host.ApiTokens;
using Yello.Host.Deployment;
using Yello.Host.Endpoints;
using Yello.Host.Outbox;
using Yello.Host.Sessions;
using Yello.Host.Spaces;
using Yello.Host.Sync;
using Yello.Infrastructure;
using Yello.Infrastructure.Email;
using Yello.Infrastructure.Persistence;
using Yello.Merge;

// The composition root, AC4's connectivity check, the product's endpoints, and - from story 1.4 -
// the whole of the cross-origin session contract: the cookie's attributes, CORS, and anti-forgery.
//
// ALL THREE ARE CONFIGURED EXACTLY ONCE, HERE. AD-7's Prevents clause bans "per-endpoint cookie
// configuration" in as many words, which is stronger than AR-14's paraphrase and is the binding
// text. Nothing outside SessionCookiePolicy sets a cookie attribute, and nothing outside
// CrossOriginPolicy decides an allowed origin.
//
// The sync WebSocket crosses the same origin boundary with the same cookie, which is why the cookie
// below does not assume HTTP only. CORS does not apply to its upgrade, so the upgrade checks Origin itself.
//
// THE SPACE BOUNDARY is the request pipeline's, from stories 1.5 and 1.6: ActiveSpaceResolution,
// attached to the route group below, resolves the active Space from the Membership row for every
// route whose pattern carries {spaceId}, scopes that request's unit of work to it in the database,
// checks the endpoint's declared capability against the FR-16 Role matrix, consults NFR-8's
// concurrent-presence bound, and records every 403 and every boundary 404 as an AccessRefusal. Story
// 2.1 adds two more, in that pipeline: an Idempotency-Key on a state-changing request is replayed
// from its record (AR-25), and a creation endpoint's declared bound is counted before it runs
// (AR-30). The two password-hashing endpoints are rate-limited by named policy. AR-3 makes a slice
// that re-implements any of these a defect. There is still no AddAuthorization,
// no UseAuthorization and no authorization policy anywhere in this file: AD-1 makes every
// authorisation decision a per-request (Account, Space) resolution, and the Role it reads comes off
// the Membership row on each request, never off a principal a policy could inspect. The pipeline
// echoes that Role in the Yello-Role response header on every 2xx and every 403 it answers, never on
// a 404, so an open tab learns a changed Role from its next answer without polling.

var builder = WebApplication.CreateBuilder(args);

// EF CORE'S COMMAND LOG IS AN AD-23 DISCLOSURE, AND MUST STAY OFF.
//
// Found at code review on 2026-09-10 by the assertion written in the same pass - it failed on its
// first run against a real Host, which is the only reason anyone knows.
//
// EF Core logs every statement it generates to Microsoft.EntityFrameworkCore.Database.Command at
// Information, and the two registration paths do not generate the same statements. A NEW address
// reaches SaveChangesAsync and logs four `INSERT INTO` lines - Account, Space, Membership,
// StatusDefinition. A KNOWN address is refused by the existence check and rolls back before any
// insert, so it logs none of them. The response is a uniform 204 either way, and the log beside it
// says exactly which registrations were duplicates.
//
// That is the precise failure AD-23 names and RegistrationLog's own remarks argue against: "a
// uniform response undone by a log line is the same leak by a slower route, and logs travel
// further than responses do." It was invisible to the log test until 2026-09-10 because that test
// counted its own message rather than reading what else was there. Parameter VALUES were never
// exposed - EF redacts them without EnableSensitiveDataLogging, and the address assertion confirms
// it - but the statement shapes alone are the whole disclosure.
//
// Filtered unconditionally rather than per environment. AD-23 is not environment-scoped, and a
// development log is still a log; PRD section 6.4's data-protection gate fires on these same rows.
// A developer who wants to watch SQL can raise this locally for as long as they are looking at it.
builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Database.Command", LogLevel.Warning);

// Read once, here, rather than inside the registration below: the same value is needed by the
// startup connectivity check, and a second GetConnectionString call would be a second place the
// resource name is resolved.
var databaseResource = BuildConstants.DatabaseResourceName();
var connectionString = builder.Configuration.GetConnectionString(databaseResource);

builder.Services.AddYelloInfrastructure(connectionString);

// The slices. Registered here rather than from Yello.Application, which would need a DI package
// its ring does not carry and its per-ring package ban would then have to be reasoned about.
builder.Services.AddScoped<RegisterAccountHandler>();
builder.Services.AddScoped<AuthenticateAccountHandler>();
builder.Services.AddScoped<SignOutHandler>();
builder.Services.AddScoped<ListStatusesHandler>();
builder.Services.AddScoped<SpaceDefaultStatusWriter>();
builder.Services.AddScoped<AddSpaceStatusHandler>();
builder.Services.AddScoped<RenameSpaceStatusHandler>();
builder.Services.AddScoped<PlaceSpaceStatusHandler>();
builder.Services.AddScoped<RemoveSpaceStatusHandler>();
builder.Services.AddScoped<ListSpacesHandler>();
builder.Services.AddScoped<IssueApiTokenHandler>();
builder.Services.AddScoped<ListApiTokensHandler>();
builder.Services.AddScoped<RevokeApiTokenHandler>();
builder.Services.AddScoped<DeleteAccountHandler>();
builder.Services.AddScoped<ListProjectsHandler>();
builder.Services.AddScoped<CreateProjectHandler>();
builder.Services.AddScoped<RenameProjectHandler>();
builder.Services.AddScoped<DeleteProjectHandler>();
builder.Services.AddScoped<CreateTaskHandler>();
builder.Services.AddScoped<ViewTaskHandler>();
builder.Services.AddScoped<EditTaskAttributesHandler>();
builder.Services.AddScoped<DeleteTaskHandler>();
builder.Services.AddScoped<EditTaskDescriptionHandler>();
builder.Services.AddScoped<ViewTaskDescriptionHandler>();
builder.Services.AddScoped<ViewTaskDescriptionStateHandler>();
builder.Services.AddScoped<JoinTaskDescriptionHandler>();
builder.Services.AddScoped<BePresentOnTaskHandler>();
builder.Services.AddScoped<MoveTaskHandler>();
builder.Services.AddScoped<MoveTaskToProjectHandler>();
builder.Services.AddScoped<MoveStatusTasksToProjectHandler>();
builder.Services.AddScoped<ViewBoardHandler>();
builder.Services.AddScoped<ViewBoardColumnHandler>();
builder.Services.AddScoped<ViewListHandler>();
builder.Services.AddScoped<ListLabelsHandler>();
builder.Services.AddScoped<DefineLabelHandler>();
builder.Services.AddScoped<DeleteLabelHandler>();
builder.Services.AddScoped<ProjectStatusDeltaWriter>();
builder.Services.AddScoped<ListProjectStatusesHandler>();
builder.Services.AddScoped<AddProjectStatusHandler>();
builder.Services.AddScoped<RenameProjectStatusHandler>();
builder.Services.AddScoped<PlaceProjectStatusHandler>();
builder.Services.AddScoped<RemoveProjectStatusHandler>();
builder.Services.AddScoped<RestoreProjectStatusHandler>();
builder.Services.AddScoped<CreateSpaceHandler>();
builder.Services.AddScoped<RenameSpaceHandler>();
builder.Services.AddScoped<DeleteSpaceHandler>();
builder.Services.AddScoped<ReadDeletionSummaryHandler>();
builder.Services.AddScoped<IssueInvitationHandler>();
builder.Services.AddScoped<ListInvitationsHandler>();
builder.Services.AddScoped<RevokeInvitationHandler>();
builder.Services.AddScoped<ViewInvitationHandler>();
builder.Services.AddScoped<AcceptInvitationHandler>();
builder.Services.AddScoped<InvitationRequest>();
builder.Services.AddScoped<ListMembershipsHandler>();
builder.Services.AddScoped<ChangeMembershipRoleHandler>();
builder.Services.AddScoped<ReadMembershipHandler>();
builder.Services.AddScoped<RemoveMembershipHandler>();
builder.Services.AddScoped<LeaveSpaceHandler>();
builder.Services.AddScoped<AssignTaskHandler>();
builder.Services.AddScoped<ListAssigneesHandler>();
builder.Services.AddScoped<OfferOwnershipHandler>();
builder.Services.AddScoped<ReadOwnershipOfferHandler>();
builder.Services.AddScoped<ReadDeclinedOwnershipOfferHandler>();
builder.Services.AddScoped<RevokeOwnershipOfferHandler>();
builder.Services.AddScoped<ReadMyOwnershipOfferHandler>();
builder.Services.AddScoped<AcceptOwnershipOfferHandler>();
builder.Services.AddScoped<DeclineOwnershipOfferHandler>();
builder.Services.AddScoped<ActingAuthority>();

// The sync channel: the lease registry, the frame dispatcher, the MembershipChanged subscriber and the Account-wide end.
builder.Services.AddSync(builder.Configuration);

// The Account-scoped context (AD-24), established by the pipeline for the two surfaces that name it.
builder.Services.AddAccountScopedResolution();

// How a Space-scoped request establishes its Account and its Space - from the Session, or from an
// API Token's row (story 1.8). The two surfaces differ in this one step and share everything after
// it (AD-4).
builder.Services.AddSingleton<ISpaceRequestEstablishment, SpaceRequestEstablishment>();

// The text merge, from its factory only: the browser runs the same one, and nothing here may name what is behind it.
// Stateless, so one instance serves every document.
builder.Services.AddSingleton<ITextMergeStrategy>(_ => TextMerge.CreateStrategy());

// How many changes follow a description's latest snapshot before a write compacts; tests lower it to cross it quickly.
builder.Services.Configure<TaskDescriptionOptions>(builder.Configuration.GetSection(TaskDescriptionOptions.SectionName));

// AUTHENTICATION. A plain cookie ticket, and no Identity builder of any kind - see
// SessionCookiePolicy for the decision, and Yello.Infrastructure/InfrastructureServices.cs for
// what "the whole of Identity that Yello wires" still means. No new package: cookie
// authentication lives in the Microsoft.AspNetCore.App shared framework, which this project
// (Microsoft.NET.Sdk.Web) already has, so Directory.Packages.props and PackageVersionPinTests'
// exact expected set are both untouched.
var sessionSetting = SessionCookiePolicy.ReadLifetimeSetting(
    builder.Configuration[SessionCookiePolicy.LifetimeConfigurationKey]);

var sessionLifetime = sessionSetting.Lifetime;

//
// API TOKENS (story 1.8, open question 5): the default is a policy scheme that forwards a request
// carrying `Authorization: Bearer` to the Token scheme ALONE, and every other request to the cookie.
// The Token scheme looks the Token up on every request, with no cache, and authenticates it only on
// a Space-scoped route that admits Tokens - see ApiTokenAuthenticationHandler. Every SignInAsync and
// SignOutAsync names the cookie scheme, so the selector never decides where a Session is written.
builder.Services
    .AddAuthentication(ApiTokenAuthentication.SelectorScheme)
    .AddCookie(SessionCookiePolicy.SchemeName, options => SessionCookiePolicy.Configure(options, sessionLifetime))
    .AddApiTokens();

// CORS, and it is read by more than CORS. .NET 10 registers an anti-request-forgery middleware by
// default whose trust list IS this policy - so what is configured here decides two defences, and a
// wildcard would disarm both. CrossOriginPolicy fails closed when nothing is configured.
var clientOrigin = builder.Configuration[CrossOriginPolicy.OriginConfigurationKey];

builder.Services.AddCors(options => CrossOriginPolicy.Configure(options, clientOrigin));

// THE INVITATION LINK'S ORIGIN (story 4.1, AC7): the same configured client origin, so the link an email carries opens
// the client CORS admits. Without a usable origin the link is origin-less - see InvitationLinks.
var usableClientOrigin = CrossOriginPolicy.Describe(clientOrigin ?? string.Empty) is null && Uri.TryCreate(clientOrigin, UriKind.Absolute, out var origin)
    ? origin
    : null;

builder.Services.AddSingleton(new InvitationLinks(usableClientOrigin));

// The assignment email's link: the same origin, with nothing after it.
builder.Services.AddSingleton(new AssignmentLinks(usableClientOrigin));
builder.Services.AddSingleton(new OwnershipOfferLinks(usableClientOrigin));

// THE EMAIL SENDER, CHOSEN BY CONFIGURATION, OR NO HOST AT ALL (story 4.1, AC11; Q13 (a)). Azure Communication
// Services with ConnectionStrings:acs; otherwise the file drop with Email:DropFolder (Development's points at a folder
// git ignores; the wire suites point it at their own); otherwise startup fails loudly here rather than a Host silently
// discarding every invitation. A deployed environment never sets Email:DropFolder - an Architecture gate holds that, and
// a Host in Azure Container Apps (CONTAINER_APP_NAME) refuses to start with it (Lee's D1 (a)). A relative drop folder is
// resolved against the content root, never the working directory, so Development's lands in the ignored artifacts/.
var emailSender = builder.Services.AddYelloEmailSender(
    builder.Configuration.GetConnectionString(EmailServices.AcsConnectionStringName),
    builder.Configuration[EmailServices.DropFolderConfigurationKey] is { Length: > 0 } dropFolder
        ? Path.GetFullPath(dropFolder, builder.Environment.ContentRootPath)
        : null,
    builder.Configuration[EmailServices.SenderConfigurationKey],
    builder.Configuration[EmailServices.ContainerAppNameVariable]);

// ANTI-FORGERY, as a token system rather than only the automatic middleware. The middleware's
// verdict is recorded on IAntiforgeryValidationFeature and read only by a form consumer, so for
// a JSON API it records a verdict nobody reads - see Yello.Contracts/Accounts/Antiforgery.cs.
// The cookie half takes the same cross-origin attributes as the Session cookie, because it has to
// survive the same journey.
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = Antiforgery.HeaderName;
    options.Cookie.Name = "yello_antiforgery";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.None;
});

// THE RATE LIMIT ON THE TWO PASSWORD-HASHING ENDPOINTS. Both spend a deliberate ~273 ms of CPU on any
// well-formed body, unauthenticated - see CredentialHashingRateLimit for the two limits and why the
// partition is never the submitted address. The per-client permits are configurable so the wire
// tests can run fast, and the resolved value is logged below unconditionally.
var permitsSetting = CredentialHashingRateLimit.ReadPermitsSetting(
    builder.Configuration[CredentialHashingRateLimit.PermitsPerWindowConfigurationKey]);

// THE PER-TOKEN RATE LIMIT, chained into the same global limiter, because AddRateLimiter's GlobalLimiter and OnRejected
// are single slots: a second call or a replaced limiter would silently drop the credential concurrency limit. See
// TokenRateLimit and RateLimitRefusal.
var tokenPermitsSetting = TokenRateLimit.ReadPermitsSetting(
    builder.Configuration[TokenRateLimit.PermitsPerWindowConfigurationKey]);

builder.Services.AddRateLimiter(options =>
{
    CredentialHashingRateLimit.Configure(options, permitsSetting.PermitsPerWindow);
    TokenRateLimit.Chain(options, tokenPermitsSetting.PermitsPerWindow);
});

builder.Services.AddSingleton(services =>
    new RefusalLogThrottle(services.GetRequiredService<TimeProvider>(), RateLimitRefusal.LogWindow));

// THE NOT-FOUND FLOOR (story 2.2, open question 7 (a)). A Space-scoped 404 is held to a fixed minimum, so a
// boundary refusal - which writes an AccessRefusal - and an in-Space not-found - which writes nothing - take
// the same time as well as the same bytes (AD-3). Measured before it was added; see NotAvailableFloor.
// Configurable, and the resolved value is logged below unconditionally.
var floorSetting = NotAvailableFloor.ReadSetting(builder.Configuration[NotAvailableFloor.ConfigurationKey]);

builder.Services.AddSingleton(floorSetting);

// The clock, injected rather than read statically, so a test can assert that every row one
// registration writes carries the same instant. The local-time properties on the date types are
// banned APIs at build in any case; this resolves to the UTC one.
builder.Services.AddSingleton(TimeProvider.System);

// The culture a request is served in, from Accept-Language, restricted to the cultures Yello
// actually has resources for. The server needs this for exactly one thing today - composing the
// Personal Space's name - but it is the hook a translation plugs into, and SupportedCultures is
// shared with the client so the two cannot disagree about what a given browser gets.
var cultures = SupportedCultures.All.Select(CultureInfo.GetCultureInfo).ToList();

builder.Services.Configure<RequestLocalizationOptions>(options =>
{
    options.DefaultRequestCulture = new RequestCulture(SupportedCultures.Default);
    options.SupportedCultures = cultures;
    options.SupportedUICultures = cultures;
});

// THE HOST'S PRODUCTION SHAPE, FROM STORY 1.10. Forwarded headers are read only when the
// infrastructure says a proxy is in front (ForwardedHeadersPolicy), and the Data Protection key ring -
// which encrypts the Session and anti-forgery cookies - is kept in the database, so a new revision or
// a cold start can still read what the previous process issued (PersistedKeyRing).
var forwardedHeaders = ProductionShape.AddProductionShape(builder);

var app = builder.Build();

// FIRST, before anything reads the scheme or the client's address: behind ingress the request arrives
// as http from the proxy, and everything below - CORS, the Secure cookies, anti-forgery, the rate
// limit's partition - must see the original scheme and the client's address instead. Then HSTS outside
// Development (NFR-6's transit clause). See ProductionShape.
ProductionShape.UseProductionShape(app, forwardedHeaders);

// Outside everything that can throw, so an unhandled exception anywhere below is a content-free 500 problem on both
// surfaces. Inside the Development exception page WebApplication adds, so Development answers the same body.
app.UseExceptionHandler(UnexpectedFailure.Options);

app.UseRequestLocalization();

// No /api answer is kept in the browser's HTTP cache (story 3.2, AC18): set once, here, for every answer under /api.
app.Use(ApiNoStore.InvokeAsync);

// An answer under a deprecated version announces its sunset; nothing else about it changes. See ApiDeprecation.
app.UseDeprecationHeaders(ApiVersions.All);

// ORDER MATTERS AND IS NOT ARBITRARY. CORS runs before authentication so that a cross-origin
// preflight - which carries no cookie by definition - is answered rather than being asked to
// authenticate. Authentication runs before the endpoints, because that is what populates
// HttpContext.User for GET /api/v1/sessions/current to read.
app.UseCors(CrossOriginPolicy.PolicyName);

// A database that is paused, resuming or unreachable is one uniform 503, never a 500 - for the Session
// revocation read, the Token lookup, Space resolution and the key ring alike. After CORS, so a browser
// can read the refusal; before authentication, which is the first thing that may reach the database.
app.Use(DatabaseAvailability.InvokeAsync);

var startupLogger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Yello.Host.Startup");

// Fails closed rather than silently: with no origin configured every browser request is refused,
// and a Host that does that without saying so is a morning lost to a CORS error in a console.
//
// A MALFORMED origin fails closed the same way and used to say nothing, because this test only
// caught a BLANK one - so the single configuration mistake most likely to be made ('https://host/app',
// a trailing space, a missing scheme) produced exactly the silent morning the warning exists to
// prevent. CrossOriginPolicy.Describe names it. Found at code review on 2026-09-19.
if (string.IsNullOrWhiteSpace(clientOrigin))
{
    SessionLog.NoClientOriginConfigured(startupLogger, CrossOriginPolicy.OriginConfigurationKey);
}
else if (CrossOriginPolicy.Describe(clientOrigin) is { } originProblem)
{
    SessionLog.ClientOriginUnusable(startupLogger, CrossOriginPolicy.OriginConfigurationKey, originProblem);
}
else
{
    // A configured origin that parses as a bare origin. Nothing to report: this is the ordinary
    // case, and a line saying so on every boot would be noise that trains a reader to skim past the
    // two branches above, which are the ones that matter.
}

// THE RESOLVED SESSION LIFETIME, ALWAYS, AND THE PROBLEM WITH IT WHEN THERE IS ONE.
//
// ReadLifetime's own remarks said the process "starts and reports the problem rather than refusing
// to boot" while nothing reported anything - a silent fallback, so a mistyped duration was
// indistinguishable from an absent one. Reporting the resolved value unconditionally is the half
// that matters: a 24x lifetime is only obvious when the number is on screen.
if (sessionSetting.Problem is { } lifetimeProblem)
{
    SessionLog.SessionLifetimeUnusable(
        startupLogger, SessionCookiePolicy.LifetimeConfigurationKey, lifetimeProblem);
}

SessionLog.SessionLifetimeResolved(startupLogger, sessionLifetime);

if (permitsSetting.Problem is { } permitsProblem)
{
    RateLimitLog.PermitsUnusable(
        startupLogger, CredentialHashingRateLimit.PermitsPerWindowConfigurationKey, permitsProblem);
}

RateLimitLog.PermitsResolved(startupLogger, permitsSetting.PermitsPerWindow, CredentialHashingRateLimit.Window);

if (tokenPermitsSetting.Problem is { } tokenPermitsProblem)
{
    RateLimitLog.PermitsUnusable(startupLogger, TokenRateLimit.PermitsPerWindowConfigurationKey, tokenPermitsProblem);
}

RateLimitLog.TokenPermitsResolved(startupLogger, tokenPermitsSetting.PermitsPerWindow, TokenRateLimit.Window);

if (floorSetting.Problem is { } floorProblem)
{
    SpaceLog.NotAvailableFloorUnusable(startupLogger, NotAvailableFloor.ConfigurationKey, floorProblem);
}

SpaceLog.NotAvailableFloorResolved(startupLogger, floorSetting.Floor);

ProductionShape.Report(startupLogger, forwardedHeaders);

StartupLog.EmailSenderResolved(startupLogger, emailSender);

app.UseAuthentication();

// After routing (which WebApplication places first) so the named policy on the two endpoints is
// visible, and after authentication; before any endpoint runs, so a refused request costs no hash.
app.UseRateLimiter();

// THE REFUSAL RECORDS' RETENTION PURGE, triggered by request traffic and at most once a day - never
// by a timer, so an idle database is never woken (AD-10). After authentication, because only an
// authenticated request - which has already read the database - may start it. See
// RefusalRetentionTrigger.
app.Use(RefusalRetentionTrigger.InvokeAsync);

// THE OUTBOX'S RECOVERY SWEEP (story 4.1, AC6): piggybacked on inbound authenticated traffic at most once a minute per
// process, and once at process start below - never on a timer, so an idle database is never woken (AD-10). See
// OutboxRecoveryTrigger.
app.Use(OutboxRecoveryTrigger.InvokeAsync);

// The process-start sweep: mail a crash left unsent is sent once the Host has started, off the startup path. It does not
// block startup, does not migrate, logs its own failure, and does not consume the piggyback throttle.
app.Lifetime.ApplicationStarted.Register(() => app.Services.GetRequiredService<IOutboxRecovery>().SweepNow());

// AC4's check lives in StartupConnectivityCheck rather than here so that a test can reach it.
// Two review passes found that nothing asserted this code at all: deleting the call, inverting
// the environment guard inside it or dropping this await was caught by nothing, and AC4 was
// evidenced only by a manual `aspire run` transcript that then went stale when both entry points
// were rewritten. tests/Yello.Tests.Slices/StartupConnectivityCheckTests.cs is the evidence now.
await StartupConnectivityCheck.RunAsync(
    app.Environment,
    app.Configuration,
    app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Yello.Host.Startup"),
    app.Lifetime.ApplicationStopping);

// AC4'S DUMMY HASH, MATERIALISED BEFORE THE FIRST REQUEST RATHER THAN BY IT.
//
// The hash a non-existent address is verified against is built on first use. Left to a request,
// that request performs a full hash IN ADDITION to its verification - roughly twice what a known
// address costs on the same cold process, one sample per process, on exactly the axis AC4 requires
// to be indistinguishable. The duration suite cannot see it because it warms each arm before
// measuring, which hides the single occurrence. Found at code review on 2026-09-19.
//
// Placed after the connectivity check so a Host that cannot reach its database still fails for that
// reason first, and costs ~273 ms of startup - the trade stated in IdentityPasswordHasher.
app.Services.WarmPasswordHashing();

// THE ROUTE TABLE. Anti-forgery is attached to the GROUP, by HTTP method, rather than named on each
// route - so AR-14's "every state-changing request" is a property of the verb rather than of anyone
// remembering to write RequireAntiforgeryToken() on the next POST somebody adds. Changed at code
// review on 2026-09-19, which found that the per-route opt-in had no gate behind it: a forgotten
// call shipped an unprotected state change with every test in this story green.
//
// AR-14 reaches registration too. It is unauthenticated, so a token there protects against nothing
// an attacker wants - but under a method-shaped rule that is not a decision anybody has to defend,
// which is how Lee settled question 5 at that review. There is no exception list to keep.
//
// SPACE RESOLUTION IS ATTACHED THE SAME WAY, by the shape of the route: every endpoint whose pattern
// carries {spaceId} is resolved because of what it is. A Space-scoped request with no Session is
// answered 401 FIRST, before anti-forgery - the authentication boundary, not a malformed request
// (story 1.6, decision 11). Resolution itself runs after anti-forgery, so a forged state change is
// refused before any Space is read. The group stamps every endpoint it maps, and the Host refuses to
// start with a {spaceId} route that lacks the stamp - one mapped on `app` would skip all of this.
// ApiRouteGroup holds the order, so a test can hold it too.
// The sync channel's upgrades, and its connections ended when the process stops.
app.UseSync();

var api = app.MapApiGroup();

// POST /api/v1/accounts. 204 on both the new-address and the already-registered paths - see
// RegisterAccountEndpoint for why the handler it calls returns nothing at all. Rate-limited.
api.MapRegisterAccount().RequireRateLimiting(CredentialHashingRateLimit.PolicyName);

// POST /api/v1/sessions. 204 with the Session cookie, or ONE 401 for every failure cause.
// Rate-limited, under the same policy and the same uniform 429.
api.MapAuthenticate().RequireRateLimiting(CredentialHashingRateLimit.PolicyName);

// DELETE /api/v1/sessions. Sign-out: ends the Account's Sessions on the server (SessionsValidAfter)
// and expires the cookie. 204 with a Session or without one; anti-forgery required, as on every
// state-changing request.
api.MapSignOut();

// GET /api/v1/sessions/current. 204 or 401 - and no anti-forgery token, because it changes no state
// and the factory above attaches nothing to a safe method.
api.MapCurrentSession();

// GET /api/v1/antiforgery/token. Issues the request token the two POSTs above must carry.
api.MapAntiforgeryToken();

// GET /api/v1/spaces/{spaceId}/statuses. The first Space-scoped route: 200, 401, or one 404 for a
// Space that does not exist and a Space the caller is not a member of alike. Declares the read
// capability, which every Role holds.
api.MapListStatuses();

// The Space's default Statuses. POST on the same path adds one, PATCH .../statuses/{statusId} renames one and POST
// .../statuses/{statusId}/place moves one, each under ConfigureSpaceDefaultStatuses (Owner and Admin) and each answering the
// whole default list. Every Project follows through its derived set; a rename some Projects renamed themselves is refused
// 409 status-rename-conflict naming them until it carries one decision for all of them. Both surfaces; no bound.
api.MapAddSpaceStatus();
api.MapRenameSpaceStatus();
api.MapPlaceSpaceStatus();
api.MapRemoveSpaceStatus();

// GET /api/v1/spaces/{spaceId}. The active Space's own answer for the context bar - its name and the
// caller's Role, as the pipeline resolved them on this request. Space-scoped like the route above.
api.MapActiveSpace();

// GET /api/v1/spaces. The Space switcher - AD-24's first Account-scoped surface: 200 with the caller's
// Spaces as identity only (an empty list included), or 401 without a Session. Never a refusal
// surface, and never reachable with an API Token (CAP-35; story 1.8).
api.MapListSpaces();

// Space creation and rename (story 3.1). POST /api/v1/spaces creates a Space owned by the caller, on the Space
// creation unit of work the AD-24 amendment of 2026-10-29 names - Session only, no capability, the Spaces-per-Account
// bound and an Account-scoped Idempotency-Key. PATCH /api/v1/spaces/{spaceId} renames the active Space under
// RenameSpace, on both surfaces.
api.MapCreateSpace();
api.MapRenameSpace();

// Space deletion (story 3.3). DELETE /api/v1/spaces/{spaceId} deletes the active Space - every Membership, Token,
// Project, Task, Label and Status with it, in one statement under the Space key alone - under DeleteSpace, the Owner's
// alone, on both surfaces; it records no idempotency record against the Space it destroys (DestroysItsSpace, AD-18's
// recorded variance). GET /api/v1/spaces/{spaceId}/deletion counts what that would take, for the confirm.
api.MapDeleteSpace();
api.MapSpaceDeletionSummary();

// API Tokens (story 1.8). POST /api/v1/spaces/{spaceId}/api-tokens issues one bound to that Space:
// Space-scoped, so the pipeline resolves the Membership and records a boundary refusal, and
// Session-only, so a Token cannot issue a Token. GET and DELETE /api/v1/account/api-tokens list and
// revoke the Account's own, on AD-24's second Account-scoped surface - Account settings.
api.MapIssueApiToken();
api.MapListApiTokens();
api.MapRevokeApiToken();

// Account deletion. DELETE /api/v1/account, on Account settings: refused 409 while the Account owns a Space,
// naming each; otherwise it leaves every Space through that Space's own leave and erases the Account row.
api.MapDeleteAccount();

// Projects (story 2.1). GET and POST /api/v1/spaces/{spaceId}/projects list and create; PATCH
// /api/v1/spaces/{spaceId}/projects/{projectId} renames. Space-scoped on both surfaces. Create declares
// ManageProjects and the Projects-per-Space bound; rename declares ManageProjects; list declares the read
// capability every Role holds. A method these routes do not map falls through to the unmatched fallback
// below - 404 not-available with no Allow header, so a route's method set is not disclosed (open
// question 9).
api.MapListProjects();
api.MapCreateProject();
api.MapRenameProject();

// Project deletion (story 2.5). DELETE /api/v1/spaces/{spaceId}/projects/{projectId} deletes the Project with every
// Task in it, under ManageProjects, on both surfaces; no bound - it adds nothing.
api.MapDeleteProject();

// Tasks and the Board (story 2.2). POST /api/v1/spaces/{spaceId}/projects/{projectId}/tasks creates a Task
// in the Project's first Status, declaring ManageTasks and the Tasks-per-Project bound, which the pipeline
// counts within the route's {projectId}. GET /api/v1/spaces/{spaceId}/projects/{projectId}/board reads the
// Board under the read capability every Role holds. Space-scoped on both surfaces.
api.MapCreateTask();
api.MapBoard();
api.MapBoardColumn();

// The List View (story 2.10). GET /api/v1/spaces/{spaceId}/projects/{projectId}/list reads one page of the Project's
// Tasks under a sort and filters, under the read capability every Role holds; Space-scoped on both surfaces.
api.MapList();

// One Task (story 2.3). GET and PATCH /api/v1/spaces/{spaceId}/tasks/{taskId} read it under the read
// capability and edit its title, Status, due date and Labels (story 2.4) under ManageTasks. No bound on the
// edit: it adds no Task. Space-scoped on both surfaces; the URL never holds the Project (FR-41).
api.MapViewTask();
api.MapEditTask();

// Task deletion (story 2.5). DELETE /api/v1/spaces/{spaceId}/tasks/{taskId} deletes the Task and its Label
// applications, under ManageTasks, on both surfaces; no bound - it adds nothing.
api.MapDeleteTask();

// A Task's description. GET /api/v1/spaces/{spaceId}/tasks/{taskId}/description reads the projection and the state an
// editor starts from, under the read capability every Role holds; POST .../description/changes admits a batch of merge
// changes, never text, under EditTaskDescriptionCollaboratively, so a Viewer is refused before the handler. Both surfaces;
// no bound.
api.MapViewTaskDescription();
api.MapViewTaskDescriptionState();
api.MapEditTaskDescription();

// Task move (story 2.6). POST /api/v1/spaces/{spaceId}/tasks/{taskId}/move places the Task in a Status after a named
// neighbour, under ManageTasks; Session only (FR-35: a position is readable, never writable, over the API); no bound.
api.MapMoveTask();
api.MapMoveTaskToProject();
api.MapMoveStatusTasksToProject();

// Labels (story 2.4). GET and POST /api/v1/spaces/{spaceId}/labels list them under the read capability every
// Role holds and define one under ManageLabels; DELETE /api/v1/spaces/{spaceId}/labels/{labelId} deletes an
// unused one under ManageLabels. Under the Space, not a Project: a Label serves every Project in it. No bound.
// Space-scoped on both surfaces.
api.MapListLabels();
api.MapDefineLabel();
api.MapDeleteLabel();

// A Project's Statuses. GET /api/v1/spaces/{spaceId}/projects/{projectId}/statuses reads its effective set under the read
// capability every Role holds; POST on it adds a Status, PATCH .../statuses/{statusId} renames one in this Project, and
// POST .../statuses/{statusId}/place moves one, each under ConfigureProjectStatusDelta (Owner and Admin). Every answer is
// the whole set. Space-scoped on both surfaces; no bound.
api.MapListProjectStatuses();
api.MapAddProjectStatus();
api.MapRenameProjectStatus();
api.MapPlaceProjectStatus();
api.MapRemoveProjectStatus();
api.MapRestoreProjectStatus();

// Invitations (story 4.1). POST /api/v1/spaces/{spaceId}/invitations issues one to an email address at a Role, under
// IssueAndRevokeInvitations (Owner and Admin), on both surfaces; 204 with no body whether or not the address has an
// Account (AD-23). The email is enqueued in the same unit of work and sent after the commit. No bound on issue.
// Story 4.2: GET on the same path lists the Space's actionable pending Invitations (address, Role, captured issuer name,
// issue date; newest first, unpaged) and DELETE .../invitations/{invitationId} revokes one - 204, 409
// invitation-not-pending for an accepted, revoked or expired one, or the unrecorded boundary 404 for an id that names
// nothing here. Both under IssueAndRevokeInvitations on both surfaces; the revoke sends no email and deletes no row.
api.MapIssueInvitation();
api.MapListInvitations();
api.MapRevokeInvitation();

// Story 4.3: the Invitation view and accept, reached by the token rather than a {spaceId}. GET /api/v1/invitations/offer
// (the token in the Yello-Invitation-Token header) answers the offer - Space name, Role, issuer name, and with a Session
// whether it is addressed to it - writing nothing, on any credential or none. POST /api/v1/invitations/acceptance
// ({ invitationToken }) is Session-only: one guarded update under the Space's Invitations lock, authorised by the caller's
// own address, then one Membership at the Invitation's Role; 200 { spaceId }, 403 invitation-for-another-account, 409
// already-a-member, or 409 bound-reached at 100 Memberships. Both answer one byte-identical 404 invitation-not-valid for a
// revoked, accepted, expired or unrecognised token, held to the not-found floor, and record no refusal. The pipeline's
// Invitation step resolves the token through the policy-free token index and keys the unit of work to that Space alone.
api.MapViewInvitation();
api.MapAcceptInvitation();

// Memberships (story 4.4). GET /api/v1/spaces/{spaceId}/memberships lists the Space's Memberships - display name, address
// as typed, Role code and whether it is the caller's - 50 a page in join order, with the true total and an opaque cursor.
// PATCH .../memberships/{membershipId} with a Role code changes one's Role: 200 with the row (or the unchanged row for the
// Role it already holds), 400 role-not-assignable for owner or an unknown code, 409 owner-role-fixed for the Owner's own
// row, the pipeline's recorded 403 beyond the caller's authority (an Admin moves Members and Viewers only), or the
// unrecorded boundary 404 for an id that names nothing here. Both under ChangeMembershipRole (Owner, Admin) on both
// surfaces. The pipeline sets the acting authority's Role sets, and a committed change publishes MembershipChanged.
// GET on the item reads one row with InSpaceNow (an unexpired presence here, by the database clock) under
// ChangeMembershipRole: what the removal confirm states. DELETE on the item removes it under RemoveMembership: 204,
// 409 ownership-held for the Owner's own row, the pipeline's recorded 403 beyond the caller's authority (an Admin removes
// Members and Viewers only; anyone may remove its own non-Owner row), or the unrecorded boundary 404. DELETE
// /api/v1/spaces/{spaceId}/membership is the caller leaving: 204, or 409 ownership-held for the Owner. It declares
// ReadProjectsAndTasks because leaving is decided by identity, not Role - the one write under that capability. A removal
// or a leave deletes the row (the Account's Tokens for the Space cascade with it) and its presence, and publishes
// MembershipChanged; an actor whose own Membership went while it waited meets the pipeline's recorded boundary 404.
api.MapListMemberships();
api.MapChangeMembershipRole();
api.MapReadMembership();
api.MapRemoveMembership();
api.MapLeaveSpace();

// Assignment. PUT /api/v1/spaces/{spaceId}/tasks/{taskId}/assignee assigns a Task to a Membership of the Space ({ membershipId })
// or unassigns it (null), under AssignTask - the matrix's own row, which no other route declares - on both surfaces: 200 with
// the Task, 400 invalid-assignee (one body for a missing, random, foreign or just-removed Membership), or the unrecorded
// boundary 404 for a Task id that names nothing here. It takes the Space's Memberships lock Shared, so it never interleaves
// with a removal, a leave or a Role change; a change to someone other than the actor enqueues one email in the same unit of
// work. GET /api/v1/spaces/{spaceId}/assignees lists every Membership as its id and display name - no address, no Role -
// under the read capability every Role holds, for the picker, the cards and the List View's Assignee filter.
api.MapAssignTask();
api.MapListAssignees();

// Ownership Offers. POST /api/v1/spaces/{spaceId}/ownership-offers ({ membershipId }) offers the Space to another Membership
// of it at any Role: 201 with the offer and a Location of the pending read, 400 invalid-offer-recipient (one body for a
// missing, random, foreign or the Owner's own Membership), or 409 ownership-offer-pending. One guarded insert under the
// Space's Memberships lock, after lapsing a pending offer past its expiry, and one email in the same unit of work. No Role
// moves. GET .../ownership-offers/pending answers the actionable pending offer (200, with the database clock's reading) or
// 204. GET .../ownership-offers/declined answers the Space's latest offer when it was declined (200, the recipient's name
// now or null) or 204: declining sends no email, so this read is how the Owner is told. DELETE .../ownership-offers/{offerId}
// revokes it - 204, 409 ownership-offer-not-pending, the unrecorded boundary 404, or the recorded boundary 404 when the
// caller's Membership went while it waited - and sends nothing. All four under OfferOwnershipTransfer (the Owner only) on
// both surfaces. A removal or leave of the recipient lapses its offer in the same transaction.
api.MapOfferOwnership();
api.MapReadOwnershipOffer();
api.MapReadDeclinedOwnershipOffer();
api.MapRevokeOwnershipOffer();

// The recipient's side, decided by row identity rather than Role, so all three declare ReadProjectsAndTasks, which every Role
// holds, on both surfaces. GET .../ownership-offers/mine answers the actionable offer naming the caller (200) or 204. POST
// .../ownership-offers/{offerId}/acceptance swaps the Roles - the Owner to Admin, then the caller to Owner, two statements
// in one transaction under the Memberships lock - and publishes both; POST .../{offerId}/decline writes Declined and moves
// nothing. Neither sends email. Anyone the offer does not name gets the unrecorded boundary 404; its named recipient on an
// offer no longer open gets 409 ownership-offer-not-pending.
api.MapReadMyOwnershipOffer();
api.MapAcceptOwnershipOffer();
api.MapDeclineOwnershipOffer();

// The sync channel. GET /api/v1/spaces/{spaceId}/sync upgrades to one WebSocket per tab, Session only, under
// the read capability every Role holds; an Origin other than the client's is refused before the Space is resolved. Each
// frame is checked against the connection's lease and judged on its own; MembershipChanged invalidates leases by push.
api.MapSync();

// Every other /api path - a malformed {spaceId} included - answers the same not-available body a
// boundary refusal does, and records nothing. Mapped on `app`, outside the group: no filter has
// anything to say about a path that matches no route.
app.MapUnmatchedApi();

// The liveness and readiness probes, outside /api: answered from process state, with no database
// round trip and nothing on a timer (AD-10). See HealthProbes.
HealthProbes.Map(app);

// The route table is complete. Refuse to start with a Space-scoped route the pipeline would not
// protect - see SpaceScopedRouteCheck.
SpaceScopedRouteCheck.EnsureEveryRouteIsResolved(app);

// Refuse to start on a version catalogue that serves three versions or withdraws one early - see ApiVersionCheck.
ApiVersionCheck.EnsureTheCatalogueHolds(ApiVersions.All, app.Services.GetRequiredService<TimeProvider>().GetUtcNow());

// RunAsync, not Run: this file is already an async entry point (the connectivity check above
// awaits), and the blocking overload would park the entry-point thread for the process
// lifetime while the async machinery it was started on sits idle. CA1849 and S6966 both say so.
await app.RunAsync();
