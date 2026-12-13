using System.Globalization;

namespace Yello.Tests.Architecture;

/// <summary>
/// The version-literal gate's plant: each shape of a version literal the gate claims to find, and two unversioned
/// <c>/api</c> literals it must pass. Scanned from this test assembly, never from production.
/// </summary>
internal static class PlantedVersionLiteral
{
    public const string Route = "/api/v3/spaces/{spaceId:guid}/projects";

    public static string Subprotocol() => "yello.sync.v3";

    public static string UpperCase() => "/API/V3/spaces";

    public static string Stem(int number) => "/api/v" + number.ToString(CultureInfo.InvariantCulture);

    public static string Interpolated(Guid spaceId) => $"/api/v3/spaces/{spaceId:D}";

    public static string Relative() => "api/v3/spaces";

    public static string Formatted(int number) => string.Format(CultureInfo.InvariantCulture, "/api/v{0}/spaces", number);

    public static string Fallback() => "/api/{**path}";

    public static string Unversioned() => "/api";
}
