namespace Aw.Sindri.Core.Workshop.Multiverse;

/// <summary>One candidate DOM element observed in a Multiverse branch world.</summary>
/// <param name="ElementKey">Stable opaque reference to the DOM node inside its world.</param>
/// <param name="TestId">Optional data-testid attribute.</param>
/// <param name="AriaRole">Optional ARIA role.</param>
/// <param name="AriaName">Optional ARIA accessible name.</param>
/// <param name="AppKey">Optional application key.</param>
/// <param name="CssSelector">Optional CSS selector.</param>
/// <param name="IsVisible">True when the element is currently visible and actionable.</param>
public sealed record DomElementCandidate(
    string ElementKey,
    SemanticTestId? TestId = null,
    string? AriaRole = null,
    string? AriaName = null,
    string? AppKey = null,
    string? CssSelector = null,
    bool IsVisible = true);
