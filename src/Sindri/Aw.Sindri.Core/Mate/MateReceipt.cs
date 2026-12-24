using System.Security.Cryptography;
using System.Text;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Mate;

/// <summary>What Sindri remembers of one message to the Mate. It never holds the text.</summary>
/// <param name="Message">The sender's id.</param>
/// <param name="Fingerprint">Tells the same text from another one.</param>
/// <param name="Outcome">What became of it; null while it is typed, and for good when Sindri stopped in between.</param>
public sealed record MateReceipt(MateMessageId Message, string Fingerprint, MateSend? Outcome)
{
    /// <summary>The fingerprint of a text under an id. The id is part of it, so equal texts don't show as equal.</summary>
    /// <param name="message">The id.</param>
    /// <param name="text">The text.</param>
    /// <returns>A SHA-256 hash in hex.</returns>
    public static string FingerprintOf(MateMessageId message, string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(message.Value + "\n" + text)));
}
