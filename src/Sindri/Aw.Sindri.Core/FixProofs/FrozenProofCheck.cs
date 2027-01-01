using System.Security.Cryptography;
using System.Text;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.FixProofs;

/// <summary>The check of a card as Sindri keeps it. A run uses these bytes, never a file an agent can still change.</summary>
/// <param name="Card">The card.</param>
/// <param name="Hash">The SHA-256 of the script, in lower-case hex.</param>
/// <param name="Script">The ui-evidence run script.</param>
/// <param name="At">When it was handed in.</param>
/// <param name="By">Who handed it in.</param>
public sealed record FrozenProofCheck(BoardCardId Card, string Hash, string Script, DateTimeOffset At, string By)
{
    /// <summary>Freezes a script.</summary>
    /// <param name="card">The card.</param>
    /// <param name="script">The script.</param>
    /// <param name="at">Now.</param>
    /// <param name="by">Who hands it in.</param>
    /// <returns>The check with its hash.</returns>
    public static FrozenProofCheck Of(BoardCardId card, string script, DateTimeOffset at, string by) => new(card, HashOf(script), script, at, by);

    /// <summary>The hash of a script.</summary>
    /// <param name="script">The script.</param>
    /// <returns>64 lower-case hex digits.</returns>
    public static string HashOf(string script) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(script)));
}
