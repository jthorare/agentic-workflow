using Aw.Sindri.Ui.Api.Workflows;
namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>What the page reads from a run's served status word.</summary>
internal static class RunStatus
{
    /// <summary>True while the run has not ended: running, waiting or queued. Its age counts from the start; an ended run's counts from its end.</summary>
    /// <param name="status">The served status.</param>
    /// <returns>True when the run is live.</returns>
    internal static bool IsLive(string status) =>
        string.Equals(status, "running", StringComparison.Ordinal) || string.Equals(status, "waiting", StringComparison.Ordinal) || string.Equals(status, "queued", StringComparison.Ordinal) || string.Equals(status, "starting", StringComparison.Ordinal);

    /// <summary>True while a cancel can be asked for: the run is running or waiting.</summary>
    /// <param name="status">The served status.</param>
    /// <returns>True when Cancel run shows.</returns>
    internal static bool CanCancel(string status) =>
        string.Equals(status, "running", StringComparison.Ordinal) || string.Equals(status, "waiting", StringComparison.Ordinal);

    /// <summary>The look of a status chip. The glyph and the word say it too, so colour is never the only signal.</summary>
    /// <param name="status">The served status.</param>
    /// <returns>Ok for succeeded and running, Attn for waiting, Fail for failed, else Neutral (queued, cancelled, skipped, and a status this build does not know).</returns>
    internal static Sindri.Contracts.ChipTone Tone(string status) => status switch
    {
        "succeeded" or "running" => Sindri.Contracts.ChipTone.Ok,
        "waiting" => Sindri.Contracts.ChipTone.Attn,
        "failed" => Sindri.Contracts.ChipTone.Fail,
        _ => Sindri.Contracts.ChipTone.Neutral,
    };

    /// <summary>The StateChipView tone word of a served status: each live state shows as itself, so a run can read Running or Waiting.</summary>
    /// <param name="status">The served status.</param>
    /// <returns>ok for succeeded, running, waiting, error for failed, else neutral (queued, cancelled, skipped, and a status this build does not know).</returns>
    internal static string ToneWord(string status) => status switch
    {
        "succeeded" => "ok",
        "running" => "running",
        "waiting" => "waiting",
        "failed" => "error",
        _ => "neutral",
    };

    /// <summary>The chip of a run: its status, or, for a run that succeeded and did not do the work, how it ended, never drawn as a success.</summary>
    /// <param name="status">The served status.</param>
    /// <param name="outcome">How the run says it ended, or null.</param>
    /// <returns>The tone, the word, the glyph, the StateChipView tone word and whether the run ended without doing the work.</returns>
    internal static (Sindri.Contracts.ChipTone Tone, string Word, string Glyph, string ToneWord, bool Ended) Chip(string status, string? outcome)
    {
        if (Sindri.Contracts.Workflows.RunOutcomeView.EndedWord(status, outcome) is { } ended)
        {
            var (endedGlyph, endedWord) = Labels.WfRunEnded(ended);
            return (Sindri.Contracts.ChipTone.Neutral, endedWord, endedGlyph, "neutral", true);
        }

        var (glyph, word) = Labels.WfChip(status);
        return (Tone(status), word, glyph, ToneWord(status), false);
    }
}
