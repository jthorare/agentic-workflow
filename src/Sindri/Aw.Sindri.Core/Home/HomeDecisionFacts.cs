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
/// replay or rebuild of the same events. A surface that does not know a fact leaves it null; a null never replaces a value another surface or an earlier pass gave.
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
        var text = string.Join('\u001f', [Version ?? string.Empty, Head ?? string.Empty, .. options]);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
    }
}
