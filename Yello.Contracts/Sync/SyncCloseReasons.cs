namespace Yello.Contracts.Sync;

/// <summary>
/// Every WebSocket close the server sends, as a code and a stable reason, declared once for the Host and the client.
/// </summary>
/// <remarks>
/// <b>The client acts on the code</b>: it reconnects after every close except <see cref="AccessEnded"/> and
/// <see cref="SessionEnded"/>. Codes sit in the 4000 range the protocol leaves to applications, echoing the HTTP status
/// each one resembles.
/// </remarks>
public static class SyncCloseReasons
{
    private const int AccessEndedCodeValue = 4403;

    private const int SessionEndedCodeValue = 4401;

    private const int RoleChangedCodeValue = 4409;

    private const int RestartingCodeValue = 4503;

    private const int ProtocolErrorCodeValue = 4400;

    private const int IdleCodeValue = 4408;

    /// <summary>
    /// The Membership or the Space is gone.
    /// </summary>
    public static int AccessEndedCode => AccessEndedCodeValue;

    /// <summary>
    /// The reason sent with <see cref="AccessEndedCode"/>.
    /// </summary>
    public static string AccessEnded => "access-ended";

    /// <summary>
    /// The Session ended: sign-out, its expiry, or the Account's deletion.
    /// </summary>
    public static int SessionEndedCode => SessionEndedCodeValue;

    /// <summary>
    /// The reason sent with <see cref="SessionEndedCode"/>.
    /// </summary>
    public static string SessionEnded => "session-ended";

    /// <summary>
    /// The Role changed and the Membership stays: the client reconnects at once under the new Role.
    /// </summary>
    public static int RoleChangedCode => RoleChangedCodeValue;

    /// <summary>
    /// The reason sent with <see cref="RoleChangedCode"/>.
    /// </summary>
    public static string RoleChanged => "role-changed";

    /// <summary>
    /// The server is stopping; the client reconnects to the next one.
    /// </summary>
    public static int RestartingCode => RestartingCodeValue;

    /// <summary>
    /// The reason sent with <see cref="RestartingCode"/>.
    /// </summary>
    public static string Restarting => "restarting";

    /// <summary>
    /// A binary message, or a message too large to judge.
    /// </summary>
    public static int ProtocolErrorCode => ProtocolErrorCodeValue;

    /// <summary>
    /// The reason sent with <see cref="ProtocolErrorCode"/>.
    /// </summary>
    public static string ProtocolError => "protocol-error";

    /// <summary>
    /// Nothing arrived within the idle limit.
    /// </summary>
    public static int IdleCode => IdleCodeValue;

    /// <summary>
    /// The reason sent with <see cref="IdleCode"/>.
    /// </summary>
    public static string Idle => "idle";
}
