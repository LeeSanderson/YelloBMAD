namespace Yello.Contracts.Tasks;

/// <summary>
/// The encoded state and version an editor of one Task's description bootstraps its replica from.
/// </summary>
/// <remarks>
/// Served only to a Role that may edit the description: the state holds deleted text as well as the text.
/// </remarks>
/// <param name="State">The encoded replica state the description's log rebuilds to.</param>
/// <param name="Version">The server's encoded version.</param>
public sealed record TaskDescriptionStateResponse(ReadOnlyMemory<byte> State, ReadOnlyMemory<byte> Version);
