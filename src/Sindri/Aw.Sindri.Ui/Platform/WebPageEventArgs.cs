namespace Aw.Sindri.Ui.Platform;

/// <summary>What happened to a web page.</summary>
/// <param name="step">What happened.</param>
/// <param name="address">The address it is about, or null when the engine names none.</param>
public sealed class WebPageEventArgs(WebPageStep step, Uri? address) : EventArgs
{
    /// <summary>What happened.</summary>
    public WebPageStep Step { get; } = step;

    /// <summary>The address it is about, or null when the engine names none.</summary>
    public Uri? Address { get; } = address;

    /// <summary>True when there is a page to go back to.</summary>
    public bool CanGoBack { get; init; }

    /// <summary>True when there is a page to go forward to.</summary>
    public bool CanGoForward { get; init; }

    /// <summary>The engine's own words for a failure, or null.</summary>
    public string? Reason { get; init; }
}
