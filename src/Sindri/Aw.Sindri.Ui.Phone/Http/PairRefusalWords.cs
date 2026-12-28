using System.Globalization;

namespace Aw.Sindri.Ui.Phone.Http;

/// <summary>What the phone, and 'sindri remote connect', say when the computer's Sindri refuses the pair call. The code of the refusal picks the words; its own text is never shown.</summary>
internal static class PairRefusalWords
{
    /// <summary>Gives the words of a refusal.</summary>
    /// <param name="code">The 'SND-' code the answer names, or null.</param>
    /// <param name="status">The HTTP status of the answer.</param>
    /// <returns>What is wrong and the next step.</returns>
    internal static string Of(string? code, int status) => code switch
    {
        "SND-REMOTE-002" => "The computer didn't take the pair code. Try again for a new one.",
        "SND-REMOTE-004" => "The computer's remote port closed while pairing. Run 'sindri remote status' on the computer, then try again.",
        "SND-REMOTE-005" => "The computer got too many wrong pair codes. Wait a minute, then try again.",
        "SND-REMOTE-009" or "SND-LEDGER-002" => "Sindri on the computer can't read its own data. Try again. If it stays, run 'sindri doctor' on the computer.",
        _ => string.Create(CultureInfo.InvariantCulture, $"The computer refused to pair (HTTP {status}). Update Sindri on both sides, then try again."),
    };
}
