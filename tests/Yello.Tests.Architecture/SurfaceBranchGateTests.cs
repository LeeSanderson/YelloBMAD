using Mono.Cecil;
using Mono.Cecil.Cil;
using Xunit;

namespace Yello.Tests.Architecture;

/// <summary>
/// No endpoint handler, body reader or service downstream of Space resolution can tell which surface called it: none reads
/// the authentication scheme, the identity's authentication type, the <c>Authorization</c> header or the Session cookie.
/// Read from the IL, so a read through a helper, a lambda or a state machine is seen alike.
/// </summary>
/// <remarks>
/// <para>
/// <b>The other half of the principal-readers gate.</b> That gate holds the readers of the Token principal to three types;
/// this one holds the raw credential - the header, the cookie and the names of the two schemes - to the types that establish
/// or end a credential. A slice that branched on either would be a second authorisation path.
/// </para>
/// <para>
/// <b>The oracle is a synthetic type</b> in this assembly (<see cref="PlantedSurfaceReader"/>), one method per shape the scan
/// claims to catch, scanned with the same predicate.
/// </para>
/// </remarks>
[Trait("Suite", "Architecture")]
[Trait("Priority", "P0")]
[Trait("Requirement", "AD-4")]
[Trait("Requirement", "FR-35")]
public sealed class SurfaceBranchGateTests
{
    /// <summary>
    /// The types that may read the credential, each with why. Every other Host or Infrastructure type is downstream of
    /// resolution and must not. The establishment, the anti-forgery filter and the sync upgrade are not here: they read
    /// the principal, which the principal-readers gate holds, and never the raw header, cookie or scheme.
    /// </summary>
    private static readonly Dictionary<string, string> AllowedReaders = new(StringComparer.Ordinal)
    {
        ["Yello.Host.ApiTokens"] = "the Token scheme: reads the bearer and builds the principal",
        ["Yello.Host.Sessions.SessionCookiePolicy"] = "the Session cookie's own configuration",
        ["Yello.Host.Sessions.SessionPrincipal"] = "builds the Session principal and names its authentication type",
        ["Yello.Host.Sessions.SessionRevocation"] = "the cookie's validation event: ends a revoked Session",
        ["Yello.Host.Endpoints.SignOutEndpoints"] = "sign-out ends the Session cookie",
        ["Yello.Host.Endpoints.AccountEndpoints"] = "Account deletion, Session-only, ends the Session cookie",
        ["Yello.Host.Deployment.DatabaseAvailability"] = "upstream of resolution: loads the key ring when a Yello cookie arrives",
        ["Program"] = "the composition root registers the schemes",
        ["Yello.Infrastructure.Email.AcsEmailSender"] = "signs its own outbound request to the email service; it never sees an inbound one",
    };

    private static readonly List<(string DeclaringType, string Name)> CredentialMembers =
    [
        ("Microsoft.AspNetCore.Http.HttpRequest", "get_Cookies"),
        ("Microsoft.AspNetCore.Http.IHeaderDictionary", "get_Authorization"),
        ("Microsoft.AspNetCore.Http.IHeaderDictionary", "get_Cookie"),
        ("System.Security.Principal.IIdentity", "get_AuthenticationType"),
        ("System.Security.Claims.ClaimsIdentity", "get_AuthenticationType"),
        ("Microsoft.AspNetCore.Authentication.AuthenticationHttpContextExtensions", "AuthenticateAsync"),
        ("Microsoft.AspNetCore.Authentication.AuthenticateResult", "get_Ticket"),
        ("Microsoft.AspNetCore.Authentication.AuthenticationTicket", "get_AuthenticationScheme"),
        ("Yello.Host.Sessions.SessionCookiePolicy", "get_SchemeName"),
        ("Yello.Host.Sessions.SessionCookiePolicy", "get_CookieName"),
        ("Yello.Host.Sessions.SessionPrincipal", "get_AuthenticationType"),
        ("Yello.Host.ApiTokens.ApiTokenPrincipal", "get_AuthenticationType"),
        ("Yello.Host.ApiTokens.ApiTokenAuthentication", "TryReadBearer"),
    ];

    // A constant is inlined at its use, so the Token scheme's names arrive as string literals, never as member reads.
    private static readonly string[] CredentialLiterals = ["Authorization", "Cookie", "Yello.ApiToken", "Yello.Credential", "yello_session"];

    // The framework's header names are static readonly fields, not constants, so a read through them is a field load.
    private static readonly string[] CredentialHeaderFields = ["Authorization", "Cookie"];

    /// <summary>
    /// No Host or Infrastructure type outside the named readers reads the scheme, the authentication type, the
    /// <c>Authorization</c> header or the Session cookie.
    /// </summary>
    [Fact]
    public void No_type_downstream_of_resolution_reads_the_scheme_the_header_or_the_cookie()
    {
        var readers = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var assembly in new[] { ProductionAssemblies.Host, ProductionAssemblies.Infrastructure })
        {
            using var module = ModuleDefinition.ReadModule(assembly.Location);

            readers.UnionWith(module.GetTypes().Where(ReadsTheCredential).Select(type => OutermostOf(type).FullName));
        }

        // Vacuity guard: the Token scheme and sign-out are found reading, so an empty scan cannot pass.
        Assert.Contains("Yello.Host.ApiTokens.ApiTokenAuthenticationHandler", readers);
        Assert.Contains("Yello.Host.Endpoints.SignOutEndpoints", readers);

        var offenders = readers.Where(name => !IsAllowed(name)).ToList();

        Assert.True(
            offenders.Count == 0,
            $"{string.Join(", ", offenders)} read the credential. A slice that can tell a Token from a Session is a second "
            + "authorisation path (AD-4); name a new reader here with its reason only if it establishes or ends a credential.");

        // Every allowed reader still reads, so a renamed or cleaned-up type cannot leave a stale exemption behind.
        Assert.Equal([], AllowedReaders.Keys.Where(allowed => !readers.Any(name => Matches(name, allowed))));
    }

    /// <summary>
    /// The oracle: the scan catches each shape it claims to - the header by property and by name, the cookie, the
    /// authentication type, an authentication call - in a planted type, and passes a method that reads none.
    /// </summary>
    [Fact]
    public void The_scan_catches_a_planted_read_of_each_shape()
    {
        using var module = ModuleDefinition.ReadModule(typeof(SurfaceBranchGateTests).Assembly.Location);

        var planted = module.GetTypes().Single(type => type.FullName == typeof(PlantedSurfaceReader).FullName);

        foreach (var name in new[]
        {
            nameof(PlantedSurfaceReader.ReadsTheHeader),
            nameof(PlantedSurfaceReader.ReadsTheHeaderByName),
            nameof(PlantedSurfaceReader.ReadsTheHeaderByTheFrameworksName),
            nameof(PlantedSurfaceReader.ReadsTheCookie),
            nameof(PlantedSurfaceReader.ReadsTheCookieHeader),
            nameof(PlantedSurfaceReader.ReadsTheCookieHeaderByTheFrameworksName),
            nameof(PlantedSurfaceReader.ReadsTheAuthenticationType),
            nameof(PlantedSurfaceReader.AuthenticatesAgainAsync),
            nameof(PlantedSurfaceReader.NamesTheTokenScheme),
        })
        {
            Assert.True(ReadsTheCredential(planted.Methods.Single(method => method.Name == name)), $"The scan missed {name}.");
        }

        Assert.False(ReadsTheCredential(planted.Methods.Single(method => method.Name == nameof(PlantedSurfaceReader.ReadsNothing))));
        Assert.False(IsAllowed(planted.FullName));
    }

    private static bool ReadsTheCredential(TypeDefinition type) =>
        type.Methods.Any(ReadsTheCredential);

    private static bool ReadsTheCredential(MethodDefinition method) =>
        method.HasBody && method.Body.Instructions.Any(IsCredentialRead);

    private static bool IsCredentialRead(Instruction instruction) => instruction.Operand switch
    {
        MethodReference called => CredentialMembers.Exists(member => member.Name == called.Name && member.DeclaringType == called.DeclaringType.FullName),
        string literal => CredentialLiterals.Contains(literal, StringComparer.OrdinalIgnoreCase),
        FieldReference field => field.DeclaringType.FullName == "Microsoft.Net.Http.Headers.HeaderNames" && CredentialHeaderFields.Contains(field.Name, StringComparer.Ordinal),
        _ => false,
    };

    private static bool IsAllowed(string typeName) => AllowedReaders.Keys.Any(allowed => Matches(typeName, allowed));

    private static bool Matches(string typeName, string allowed) =>
        typeName == allowed || typeName.StartsWith(allowed + ".", StringComparison.Ordinal);

    private static TypeDefinition OutermostOf(TypeDefinition type)
    {
        while (type.DeclaringType is not null)
        {
            type = type.DeclaringType;
        }

        return type;
    }
}
