namespace Yello.Contracts.Tasks;

/// <summary>
/// One Task's description as text: what every Role that reads is served.
/// </summary>
/// <remarks>
/// Kept off <see cref="TaskResponse"/>, which every Board, List and Task view shares, so a page of Tasks carries no
/// description. The state an editor bootstraps from is <see cref="TaskDescriptionStateResponse"/>, on its own route,
/// because it carries every deleted character.
/// </remarks>
/// <param name="Text">The projection: the description as plain text, empty when there is none.</param>
public sealed record TaskDescriptionResponse(string Text);
