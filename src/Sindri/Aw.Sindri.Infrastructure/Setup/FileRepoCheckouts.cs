using Aw.Sindri.Core.Setup;

namespace Aw.Sindri.Infrastructure.Setup;

/// <summary>
/// A repo path is a checkout when it holds '.git': a folder for a clone, a file for a worktree (#3371). No git process runs, so every context read can ask.
/// A plain folder inside another checkout has no '.git' of its own and is not one, where git would read the parent's commits. A '.git' that is there but
/// broken (an empty folder, a file naming no gitdir) still counts as a checkout, so its reads fail with SND-CONTEXT-048 as before.
/// </summary>
internal sealed class FileRepoCheckouts : IRepoCheckouts
{
    public RepoCheckout Of(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!Directory.Exists(path))
        {
            return RepoCheckout.Missing;
        }

        var git = Path.Combine(path, ".git");
        return Directory.Exists(git) || File.Exists(git) ? RepoCheckout.Checkout : RepoCheckout.PlainFolder;
    }

    public FolderReach Reach(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        try
        {
            // why: Directory.Exists says 'no' for a folder behind one that may not be entered, so the folder is asked and listed
            if (!File.GetAttributes(path).HasFlag(FileAttributes.Directory))
            {
                return FolderReach.Gone;
            }

            using var entries = Directory.EnumerateFileSystemEntries(path).GetEnumerator();
            _ = entries.MoveNext();
            return FolderReach.Present;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return FolderReach.Gone;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return FolderReach.Unreadable;
        }
    }
}
