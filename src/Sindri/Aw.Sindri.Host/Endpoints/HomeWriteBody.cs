namespace Aw.Sindri.Host.Endpoints;

/// <summary>The body of POST /sindri/home/rows/{id}/done, /undo and /snooze (home spec §8).</summary>
/// <param name="Version">The row version the owner read; missing is SND-HOME-011.</param>
/// <param name="HeadSha">The PR head the owner saw, kept with a Done on a PR row; null otherwise.</param>
/// <param name="Until">Snooze only: typed time such as <c>fri 14:00</c>; exactly one of this and <paramref name="Preset"/>.</param>
/// <param name="Preset">Snooze only: later-today, tomorrow, monday or next-week.</param>
/// <param name="UnlessReplied">Snooze only: wake early on addressed activity.</param>
internal sealed record HomeWriteBody(long? Version = null, string? HeadSha = null, string? Until = null, string? Preset = null, bool UnlessReplied = false);
