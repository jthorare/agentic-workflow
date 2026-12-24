namespace Aw.Sindri.Core.Digests;

/// <summary>What a digest says (issue 5255), by project.</summary>
/// <param name="Groups">The projects in name order, then the lines with no project. Never empty: a digest with nothing new is not delivered.</param>
/// <param name="Omitted">How many more lines there were past the limit, or that the reader may not see.</param>
public sealed record DailyDigest(IReadOnlyList<DigestGroup> Groups, int Omitted = 0)
{
    /// <summary>The most lines one digest lists.</summary>
    public const int MaxEntries = 100;
}
