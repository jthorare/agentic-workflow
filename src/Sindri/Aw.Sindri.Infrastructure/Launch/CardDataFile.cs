using Aw.Kernel;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>The file in a worktree that holds the card's title and notes beside a column's skill line (issue 6782).</summary>
internal static class CardDataFile
{
    internal const string Name = ".sindri-card.md";

    internal static async ValueTask<Error?> Write(string workDir, string card, CancellationToken cancellationToken)
    {
        await File.WriteAllTextAsync(Path.Combine(workDir, Name), card + "\n", cancellationToken).ConfigureAwait(false);
        return null;
    }
}
