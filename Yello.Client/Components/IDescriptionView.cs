namespace Yello.Client.Components;

/// <summary>
/// The panel's editor, as a <see cref="DescriptionSession"/> sees it while the panel shows the session.
/// </summary>
internal interface IDescriptionView
{
    /// <summary>
    /// Runs a change to the replica between reading the field and writing it back, on the panel's own thread, and
    /// renders what it came to.
    /// </summary>
    /// <param name="change">The change.</param>
    /// <returns>A task.</returns>
    Task ChangeAsync(Action change);

    /// <summary>
    /// The Task was deleted while it was edited.
    /// </summary>
    /// <returns>A task.</returns>
    Task DeletedAsync();
}
