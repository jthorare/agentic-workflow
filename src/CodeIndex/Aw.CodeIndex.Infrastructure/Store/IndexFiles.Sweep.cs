using Aw.CodeIndex.Core.Values;

namespace Aw.CodeIndex.Infrastructure.Store;

internal sealed partial class IndexFiles
{
    /// <summary>
    /// Deletes the index files of the repo (exactly the index file pattern) that no pointer names, that no interrupted or unleased build is making and that nobody holds a lease on.
    /// A file older than the live one is superseded and goes at once; a newer one stays for 10 minutes. An interrupted build of any repo, and the unpublished vectors of any repo, go after 7 days: the repo may have left the profile.
    /// A file that can't be checked or deleted stays, and the sweep goes on.
    /// </summary>
    internal void Sweep(RepoName repo, DateTimeOffset now)
    {
        if (!Directory.Exists(Root))
        {
            return;
        }

        Attempt(() => DropExpired(now));
        Attempt(() => SweepFiles(repo, now));
    }

    private void SweepFiles(RepoName repo, DateTimeOffset now)
    {
        var pattern = IndexFilePattern(repo);
        var files = new DirectoryInfo(Root).GetFiles($"{repo.Value}.*")
            .Select(f => (Match: pattern.Match(f.Name), Written: WrittenAt(f)))
            .Where(static f => f.Match.Success)
            .GroupBy(static f => f.Match.Groups["ulid"].Value, static f => f.Written, StringComparer.Ordinal);
        foreach (var file in files)
        {
            var young = now - new DateTimeOffset(file.Max()) <= _leftoverAge;
            Attempt(() => DeleteUnleased(DbPath(repo, file.Key), () => Unwanted(repo, file.Key, young)));
        }
    }

    // The records are read before the pointer: a publisher swaps the pointer and only then clears them, so one of the reads names its file.
    private bool Unwanted(RepoName repo, string ulid, bool young)
    {
        // A build that .building names and that has no lease file is one of a Sindri that takes no lease, or has not taken it yet.
        var building = string.Equals(ulid, Recorded(BuildingPath(repo)), StringComparison.Ordinal) && !File.Exists(LeasePath(DbPath(repo, ulid)));
        if (building || string.Equals(ulid, Recorded(InterruptedPath(repo)), StringComparison.Ordinal))
        {
            return false;
        }

        var pointer = ReadPointer(repo);
        LiveRead?.Invoke(ulid);
        if (pointer.IsError || string.Equals(ulid, pointer.Value, StringComparison.Ordinal))
        {
            return false;
        }

        var superseded = pointer.Value is { } live && string.CompareOrdinal(ulid, live) < 0;
        return superseded || !young;
    }

    // Asked twice: before the lock, so that a file that stays gets no lease file, and under it, where the answer can't go stale.
    private static void DeleteUnleased(string path, Func<bool> unwanted)
    {
        if (!unwanted())
        {
            return;
        }

        // On Windows the lease file can only be deleted by a handle that shares deletion.
        using var alone = TryLock(path, FileAccess.ReadWrite, OperatingSystem.IsWindows() ? FileShare.Delete : FileShare.None);
        if (alone is not null && unwanted())
        {
            DeleteWithSidecars(path);
        }
    }

    private static void Attempt(Action delete)
    {
        try
        {
            delete();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // the file stays for a later sweep
        }
    }

    // A build never goes on with an expired file (SqliteIndexStore.OpenInterrupted), so this never deletes one that a running build uses. An embed run has its vectors locked alone.
    private void DropExpired(DateTimeOffset now)
    {
        foreach (var record in new DirectoryInfo(Root).EnumerateFiles("*" + InterruptedSuffix))
        {
            if (RepoName.TryFrom(record.Name[..^InterruptedSuffix.Length], out var repo) && InterruptedBuild(repo) is { } ulid && Expired(DbPath(repo, ulid), now))
            {
                Attempt(() => DropExpired(repo, ulid, now));
            }
        }

        foreach (var vectors in new DirectoryInfo(Root).EnumerateFiles("*" + VectorsSuffix))
        {
            Attempt(() => DropVectors(vectors.FullName, now));
        }
    }

    private static void DropVectors(string path, DateTimeOffset now)
    {
        if (!Expired(path, now))
        {
            return;
        }

        using var alone = TryLock(path, FileAccess.ReadWrite, FileShare.None);
        if (alone is not null && Expired(path, now))
        {
            SqliteVectorStage.Delete(path);
        }
    }

    private void DropExpired(RepoName repo, string ulid, DateTimeOffset now)
    {
        var path = DbPath(repo, ulid);
        DeleteUnleased(path, () => Expired(path, now));
        if (!File.Exists(path))
        {
            ClearInterruptible(repo, ulid);
        }
    }
}
