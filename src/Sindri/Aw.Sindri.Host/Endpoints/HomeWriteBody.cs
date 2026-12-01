namespace Aw.Sindri.Host.Endpoints;

/// <summary>The body of POST /sindri/home/rows/{id}/done and /undo (home spec §8).</summary>
/// <param name="Version">The row version the owner read; missing is SND-HOME-011.</param>
/// <param name="HeadSha">The PR head the owner saw, kept with a Done on a PR row; null otherwise.</param>
internal sealed record HomeWriteBody(long? Version = null, string? HeadSha = null);
