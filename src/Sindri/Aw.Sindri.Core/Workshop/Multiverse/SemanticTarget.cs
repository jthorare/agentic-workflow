namespace Aw.Sindri.Core.Workshop.Multiverse;

/// <summary>
/// Ranked semantic locator for Multiverse replay (testId &gt; ARIA role+name &gt; appKey &gt; CSS selector).
/// Deliberately carries no pixel coordinates so replay never falls back to blind clicks.
/// </summary>
/// <param name="TestId">Optional data-testid value (rank 1).</param>
/// <param name="AriaRole">Optional ARIA role (rank 2, paired with <paramref name="AriaName"/>).</param>
/// <param name="AriaName">Optional ARIA accessible name (rank 2, paired with <paramref name="AriaRole"/>).</param>
/// <param name="AppKey">Optional stable application key (rank 3).</param>
/// <param name="CssSelector">Optional CSS selector (rank 4).</param>
public sealed record SemanticTarget(
    SemanticTestId? TestId = null,
    string? AriaRole = null,
    string? AriaName = null,
    string? AppKey = null,
    string? CssSelector = null)
{
    /// <summary>True when no semantic locator field is populated.</summary>
    public bool IsEmpty =>
        TestId is null
        && string.IsNullOrWhiteSpace(AriaRole)
        && string.IsNullOrWhiteSpace(AriaName)
        && string.IsNullOrWhiteSpace(AppKey)
        && string.IsNullOrWhiteSpace(CssSelector);

    /// <summary>Returns a concise human-readable label for the highest-priority locator present.</summary>
    /// <returns>Primary anchor label.</returns>
    public string RankedLabel()
    {
        if (TestId is { } testId)
        {
            return $"testId={testId.Value}";
        }

        if (!string.IsNullOrWhiteSpace(AriaRole) || !string.IsNullOrWhiteSpace(AriaName))
        {
            var role = string.IsNullOrWhiteSpace(AriaRole) ? "any" : AriaRole.Trim();
            var name = string.IsNullOrWhiteSpace(AriaName) ? "*" : AriaName.Trim();
            return $"role={role} name=\"{name}\"";
        }

        if (!string.IsNullOrWhiteSpace(AppKey))
        {
            return $"appKey={AppKey.Trim()}";
        }

        return !string.IsNullOrWhiteSpace(CssSelector)
            ? $"selector={CssSelector.Trim()}"
            : "unknown-target";
    }
}
