using Aw.Sindri.Ui.Api.Projects;

namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>
/// What the Projects page says about Linear's state, in plain words. Two served facts can both be true at once: the viewer's name (an identity Sindri stored when Linear last answered)
/// and "Linear needs a token" (the profile lists teams but names no token). Without a key the name is shown as last seen, and the sentence says what is wrong and when Linear was last read.
/// </summary>
internal static class ProjectsLinear
{
    /// <summary>True when the served code says the profile has no Linear token.</summary>
    /// <param name="list">The served list.</param>
    /// <returns>True for the missing-key code.</returns>
    internal static bool IsKeyMissing(ProjectList list) => string.Equals(list.EmptyCode, "linear-key-missing", StringComparison.Ordinal);

    /// <summary>True when the page offers Connect Linear: no key, or Linear not connected at all.</summary>
    /// <param name="list">The served list.</param>
    /// <returns>True when Connect Linear helps.</returns>
    internal static bool OffersConnect(ProjectList list) => IsKeyMissing(list) || string.Equals(list.EmptyCode, "linear-missing", StringComparison.Ordinal);

    /// <summary>The sentence the page shows: the served one, except the missing-key one, which is said in plain words with the last read (no terminal command).</summary>
    /// <param name="list">The served list.</param>
    /// <param name="now">The instant "ago" counts from.</param>
    /// <returns>The sentence, or null.</returns>
    internal static string? Sentence(ProjectList list, DateTimeOffset now)
    {
        if (!IsKeyMissing(list))
        {
            return list.Empty;
        }

        // Only Linear's own rows: a newer GitHub sync says nothing about when Linear was last read.
        var last = list.Freshness.Where(static f => f.Source.StartsWith("linear", StringComparison.Ordinal)).Select(static f => f.At ?? default).DefaultIfEmpty().Max();
        return Labels.ProjectsNoKey(last == default ? string.Empty : Labels.AgoWords(now - last));
    }

    /// <summary>The freshness line: each source, then who Linear says the owner is ("last seen as" without a key).</summary>
    /// <param name="list">The served list.</param>
    /// <returns>The line.</returns>
    internal static string Freshness(ProjectList list)
    {
        var parts = list.Freshness.Select(f => Labels.ProjectFreshnessPart(UntrustedText.Line(f.Source), UntrustedText.Line(f.Text))).ToList();
        if (list.Viewer is { } served)
        {
            var viewer = UntrustedText.Line(served);
            parts.Add(IsKeyMissing(list) ? Labels.ProjectViewerLastSeen(viewer) : Labels.ProjectViewer(viewer));
        }

        return string.Join(" · ", parts);
    }

    /// <summary>The failing sources joined with " · "; empty when none fail.</summary>
    /// <param name="list">The served list.</param>
    /// <returns>The failing source parts.</returns>
    internal static string FreshnessProblems(ProjectList list) =>
        string.Join(" · ", list.Freshness.Where(IsFailing).Select(PlainPart));

    /// <summary>The non-failing sources and the viewer joined with " · "; shown in subtle text beside failing sources.</summary>
    /// <param name="list">The served list.</param>
    /// <returns>The non-failing parts and viewer.</returns>
    internal static string FreshnessOk(ProjectList list)
    {
        List<string> parts = [.. list.Freshness.Where(static f => !IsFailing(f)).Select(PlainPart)];
        if (list.Viewer is { } served)
        {
            var viewer = UntrustedText.Line(served);
            parts.Add(IsKeyMissing(list) ? Labels.ProjectViewerLastSeen(viewer) : Labels.ProjectViewer(viewer));
        }

        return string.Join(" · ", parts);
    }

    /// <summary>The failing sources' error codes for a tooltip; null when no failing source carries a code.</summary>
    /// <param name="list">The served list.</param>
    /// <returns>The codes joined with " · ", or null.</returns>
    internal static string? FreshnessDetail(ProjectList list)
    {
        List<string> parts = [];
        foreach (var row in list.Freshness)
        {
            if (IsFailing(row) && row.Code is { Length: > 0 } code)
            {
                parts.Add(Labels.ProjectFreshnessDetailPart(UntrustedText.Line(row.Source), UntrustedText.Line(code)));
            }
        }

        return parts.Count > 0 ? string.Join(" · ", parts) : null;
    }

    /// <summary>The Connect button's words when any failing source asks for reconnect; null otherwise.</summary>
    /// <param name="list">The served list.</param>
    /// <returns>"Connect Linear", "Connect GitHub", "Open Connections", or null.</returns>
    internal static string? FreshnessReconnectText(ProjectList list)
    {
        List<ProjectFreshnessView> needing = [.. list.Freshness.Where(static f => IsFailing(f) && f.Reconnect)];
        if (needing.Count == 0)
        {
            return null;
        }

        return needing.TrueForAll(static f => string.Equals(f.Source, "linear", StringComparison.Ordinal) || string.Equals(f.Source, "linear-projects", StringComparison.Ordinal))
            ? Labels.LinearConnect
            : needing.TrueForAll(static f => string.Equals(f.Source, "github", StringComparison.Ordinal))
                ? Labels.ProjectsConnectGitHub
                : Labels.ProjectsOpenConnections;
    }

    private static string PlainPart(ProjectFreshnessView row) => Labels.ProjectFreshnessPart(UntrustedText.Line(row.Source), UntrustedText.Line(row.Text));

    private static bool IsFailing(ProjectFreshnessView row) => string.Equals(row.State, "failing", StringComparison.Ordinal);
}
