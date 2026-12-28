namespace Aw.Sindri.Ui.Platform;

/// <summary>What the viewer did with review findings (<see cref="UiPreferences"/>, continued; issue 6742).</summary>
internal sealed partial record UiPreferences
{
    /// <summary>The findings map with one mark set, or taken away when <paramref name="state"/> is null; the pull request goes last, so the oldest drop first.</summary>
    internal IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> WithFindingMark(string pull, string finding, string? state)
    {
        var next = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);
        foreach (var (key, marks) in ReviewsFindings ?? new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal))
        {
            if (!string.Equals(key, pull, StringComparison.Ordinal))
            {
                next[key] = marks;
            }
        }

        var own = new Dictionary<string, string>(ReviewsFindings?.GetValueOrDefault(pull) ?? new Dictionary<string, string>(StringComparer.Ordinal), StringComparer.Ordinal);
        if (state is null)
        {
            _ = own.Remove(finding);
        }
        else
        {
            own[finding] = state;
        }

        if (own.Count > 0)
        {
            next[pull] = own;
        }

        return next;
    }
}
