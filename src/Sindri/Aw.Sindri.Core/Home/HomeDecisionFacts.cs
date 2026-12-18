using System.Security.Cryptography;
using System.Text;

namespace Aw.Sindri.Core.Home;

/// <summary>
/// The facts that make a decision the same ask or a new one (issue 5250). A decision the owner answered comes back only when one of these moved; this list is what
/// "materially changed" means:
/// <list type="number">
/// <item><description><see cref="Version"/>: the source's own count of the ask (a question's version, the turn a waiting session stopped on, a review round).</description></item>
/// <item><description><see cref="Head"/>: the commit the ask is about (a pull request's head sha).</description></item>
/// <item><description><see cref="Options"/>: the choices offered, compared as a set.</description></item>
/// </list>
/// Not in the list, so never a reason to reopen: the read time, the age, the title or question wording, the rank, the links, which surfaces report it, and a
/// replay or rebuild of the same events. A surface that does not know a fact leaves it null; a null never replaces a value another surface or an earlier pass gave,
/// and learning a fact that was unknown until now is not a change. A value the decision had before is not a change either (even when the ask returns to it), so a surface that still reports the old
/// state after the answer opens nothing (<see cref="HomeDecision.Seen"/>).
/// </summary>
/// <param name="Version">The source's count of the ask, or null.</param>
/// <param name="Head">The commit the ask is about, or null.</param>
/// <param name="Options">The choices offered; empty for a free answer.</param>
public sealed record HomeDecisionFacts(string? Version = null, string? Head = null, IReadOnlyList<string>? Options = null)
{
    /// <summary>Facts with nothing known.</summary>
    public static HomeDecisionFacts None { get; } = new();

    /// <summary>These facts with every unknown one taken from <paramref name="other"/>.</summary>
    /// <param name="other">The facts to fall back on, or null.</param>
    /// <returns>The merged facts.</returns>
    public HomeDecisionFacts Over(HomeDecisionFacts? other) => other is null
        ? this
        : new HomeDecisionFacts(Version ?? other.Version, Head ?? other.Head, Options is { Count: > 0 } ? Options : other.Options);

    /// <summary>The digest of the three facts: equal digests are the same ask.</summary>
    /// <returns>16 lowercase hex characters.</returns>
    public string Digest()
    {
        var options = (Options ?? []).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
        return Hash([Version ?? string.Empty, Head ?? string.Empty, .. options]);
    }

    /// <summary>Each known fact as 'version:&lt;value&gt;', 'head:&lt;value&gt;' or 'options:&lt;hash of the set&gt;'.</summary>
    /// <returns>The known facts; none for <see cref="None"/>.</returns>
    public IReadOnlyList<string> Values() => [.. Fields().Where(static f => f.Value is not null).Select(static f => $"{f.Name}:{f.Value}")];

    /// <summary>Whether a fact both sides know has two values: the two are different asks.</summary>
    /// <param name="other">The other facts.</param>
    /// <returns>True when at least one fact differs.</returns>
    public bool Conflicts(HomeDecisionFacts other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Fields().Zip(other.Fields()).Any(static p => Differs(p.First.Value, p.Second.Value));
    }

    /// <summary>Whether these facts are a materially changed ask: a fact that was known has a value the decision never had.</summary>
    /// <param name="known">The decision's facts until now.</param>
    /// <param name="seen">Every value the decision had, as <see cref="Values"/> writes them.</param>
    /// <returns>True when a known fact moved to a new value.</returns>
    public bool Moved(HomeDecisionFacts known, IReadOnlyList<string> seen)
    {
        ArgumentNullException.ThrowIfNull(known);
        return Fields().Zip(known.Fields()).Any(p => Differs(p.First.Value, p.Second.Value) && !seen.Contains($"{p.First.Name}:{p.First.Value}", StringComparer.Ordinal));
    }

    // why: an unknown fact says nothing, so it never differs
    private static bool Differs(string? one, string? two) => one is not null && two is not null && !string.Equals(one, two, StringComparison.Ordinal);

    private static string Hash(IReadOnlyList<string> parts) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\u001f', parts))))[..16];

    private (string Name, string? Value)[] Fields() =>
    [
        ("version", Version),
        ("head", Head),
        ("options", Options is { Count: > 0 } ? Hash([.. Options.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)]) : null),
    ];
}
