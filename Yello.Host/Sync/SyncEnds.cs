using System.Text.Json;
using Yello.Contracts.Sync;

namespace Yello.Host.Sync;

/// <summary>
/// The contract's close codes and reasons, as the ends the channel sends.
/// </summary>
internal static class SyncEnds
{
    internal static SyncEnd AccessEnded { get; } = new(SyncCloseReasons.AccessEndedCode, SyncCloseReasons.AccessEnded);

    internal static SyncEnd SessionEnded { get; } = new(SyncCloseReasons.SessionEndedCode, SyncCloseReasons.SessionEnded);

    internal static SyncEnd RoleChanged { get; } = new(SyncCloseReasons.RoleChangedCode, SyncCloseReasons.RoleChanged);

    internal static SyncEnd Restarting { get; } = new(SyncCloseReasons.RestartingCode, SyncCloseReasons.Restarting);

    internal static SyncEnd ProtocolError { get; } = new(SyncCloseReasons.ProtocolErrorCode, SyncCloseReasons.ProtocolError);

    internal static SyncEnd Idle { get; } = new(SyncCloseReasons.IdleCode, SyncCloseReasons.Idle);
}

/// <summary>
/// The frames' JSON: camel-case members and base64 bytes, as the REST contracts are written.
/// </summary>
internal static class SyncJson
{
    internal static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web);
}
