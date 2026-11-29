namespace Yello.Host.Sync;

/// <summary>
/// The sync channel's settings, under <c>Sync</c>.
/// </summary>
public sealed class SyncOptions
{
    /// <summary>
    /// The configuration section.
    /// </summary>
    public static string SectionName => "Sync";

    /// <summary>
    /// How long a connection may send nothing before it is closed <c>idle</c>. The client pings every 30 s, so a live tab
    /// never meets it; the ingress severs an idle connection at 240 s, so this ends one well before that. Tests lower it.
    /// </summary>
    public TimeSpan IdleLimit { get; set; } = TimeSpan.FromSeconds(75);
}
