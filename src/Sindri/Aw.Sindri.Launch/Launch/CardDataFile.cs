using System.Text;
using Aw.Kernel;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>The file in a worktree that holds the card's title and notes beside a column's skill line (issue 6782).</summary>
internal static class CardDataFile
{
    internal const string Name = ".sindri-card.md";

    internal static async ValueTask<Error?> Write(string workDir, string card, CancellationToken cancellationToken)
    {
        var folder = new DirectoryInfo(workDir);
        if (folder.LinkTarget is not null || !Path.Exists(Path.Combine(folder.FullName, ".git")))
        {
            return KernelErrors.Unavailable.With($"the card's file is written into a worktree only, and {workDir} is not one");
        }

        try
        {
            // why: the file is always written new
            var path = Path.Combine(folder.FullName, Name);
            File.Delete(path);
            var file = new FileStream(path, new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Options = FileOptions.Asynchronous });
            await using (file.ConfigureAwait(false))
            {
                await file.WriteAsync(Encoding.UTF8.GetBytes(card + "\n"), cancellationToken).ConfigureAwait(false);
            }

            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return KernelErrors.Unavailable.With($"the card's file could not be written: {e.Message}");
        }
    }
}
