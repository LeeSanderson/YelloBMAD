namespace Yello.Client.Spaces;

/// <summary>
/// What the tab shows once its access to the active Space has ended: the banner, and the person's own unsent text.
/// </summary>
/// <remarks>
/// <para>
/// <b>Not Space-scoped, deliberately.</b> It is filled after the Space's purge has run and must outlive it, so it is not
/// registered with <see cref="ActiveSpaceState.RegisterPurge"/>. It holds nothing of the Space: no name, no Task, no other
/// person's text. The Session's purge drops it, and the next navigation or arrival clears it.
/// </para>
/// </remarks>
public sealed class AccessEnded
{
    /// <summary>
    /// Raised whenever what is shown changes.
    /// </summary>
    public event EventHandler? Changed;

    /// <summary>
    /// Gets a value indicating whether the access-ended surface is shown.
    /// </summary>
    public bool Active { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the banner is shown; Dismiss hides it and keeps the text.
    /// </summary>
    public bool BannerShown { get; private set; }

    /// <summary>
    /// Gets the person's own text that was never admitted, or <c>null</c> when there was none.
    /// </summary>
    public string? Retained { get; private set; }

    /// <summary>
    /// Gets a count that grows with every <see cref="Show"/>, so the surface focuses each banner once.
    /// </summary>
    public int Shown { get; private set; }

    /// <summary>
    /// Shows the banner, with the person's own unsent text below it when there is any.
    /// </summary>
    /// <param name="retained">The text, or <c>null</c>.</param>
    public void Show(string? retained)
    {
        Active = true;
        BannerShown = true;
        Retained = string.IsNullOrEmpty(retained) ? null : retained;
        Shown++;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// The person dismissed the banner: the text stays until they navigate.
    /// </summary>
    public void Dismiss()
    {
        if (!BannerShown)
        {
            return;
        }

        BannerShown = false;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Drops the banner and the text.
    /// </summary>
    public void Clear()
    {
        if (!Active)
        {
            return;
        }

        Active = false;
        BannerShown = false;
        Retained = null;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
