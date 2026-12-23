using System.Text.RegularExpressions;
using Aw.CodeIndex.Core;
using Aw.CodeIndex.Core.Values;
using Aw.Kernel;

namespace Aw.CodeIndex.Infrastructure.Store;

/// <summary>
/// The files of the per-repo indexes in one directory (spec §4.1): <c lang="text">&lt;repo&gt;.&lt;ulid&gt;.db</c> index files, the one-line
/// pointer <c lang="text">&lt;repo&gt;.current</c> that names the live ULID, <c lang="text">&lt;repo&gt;.building</c>, which names the running build's file,
/// and <c lang="text">&lt;repo&gt;.interrupted</c>, which names the build file the next build goes on with when its own build never ends.
/// </summary>
internal sealed class IndexFiles(string directory)
{
    private static readonly TimeSpan _leftoverAge = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan _interruptedAge = TimeSpan.FromDays(7);
    private const string InterruptedSuffix = ".interrupted";
    private const UnixFileMode PrivateFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const UnixFileMode PrivateDirectory = PrivateFile | UnixFileMode.UserExecute;

    internal string Root { get; } = directory;

    internal string DbPath(RepoName repo, string ulid) => Path.Combine(Root, $"{repo.Value}.{ulid}.db");

    internal string PointerPath(RepoName repo) => Path.Combine(Root, $"{repo.Value}.current");

    internal string BuildingPath(RepoName repo) => Path.Combine(Root, $"{repo.Value}.building");

    internal string InterruptedPath(RepoName repo) => Path.Combine(Root, repo.Value + InterruptedSuffix);

    /// <summary>Reads the pointer without following a symlink and without creating anything.</summary>
    /// <returns>The live ULID, null when there is no pointer, or SND-CODEIDX-010 when the pointer is a link or not a ULID.</returns>
    internal Result<string?> ReadPointer(RepoName repo)
    {
        var pointer = new FileInfo(PointerPath(repo));
        if (pointer.LinkTarget is not null)
        {
            return Damaged("the pointer is a symbolic link");
        }

        if (!pointer.Exists)
        {
            return (string?)null;
        }

        var text = pointer.Length is > 0 and <= 64 ? File.ReadAllText(pointer.FullName).Trim() : string.Empty;
        return Ulid.IsValid(text) ? (Result<string?>)text : Damaged("the pointer does not name a build file");
    }

    /// <summary>The live index file the pointer names.</summary>
    /// <returns>Its path, null when there is no pointer, or SND-CODEIDX-010 when the pointer is bad or the file is missing or a link.</returns>
    internal Result<string?> LivePath(RepoName repo)
    {
        var pointer = ReadPointer(repo);
        if (pointer.IsError || pointer.Value is not { } ulid)
        {
            return pointer;
        }

        var file = new FileInfo(DbPath(repo, ulid));
        return file.LinkTarget is null && file.Exists ? (Result<string?>)file.FullName : Damaged("the pointer names a file that is not there");
    }

    internal void EnsureDirectory() => _ = OperatingSystem.IsWindows() ? Directory.CreateDirectory(Root) : Directory.CreateDirectory(Root, PrivateDirectory);

    /// <summary>Creates an empty file, private to the owner, that must not exist yet.</summary>
    internal static FileStream CreatePrivate(string path)
    {
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = PrivateFile;
        }

        return new FileStream(path, options);
    }

    /// <summary>Publishes a new live ULID: writes <c lang="text">.current.tmp</c> beside the pointer, then renames it over the pointer.</summary>
    internal async Task SwapPointer(RepoName repo, string ulid, CancellationToken cancellationToken)
    {
        var temporary = PointerPath(repo) + ".tmp";
        File.Delete(temporary);
        var stream = CreatePrivate(temporary);
        await using (stream.ConfigureAwait(false))
        {
            await stream.WriteAsync(System.Text.Encoding.ASCII.GetBytes(ulid + "\n"), cancellationToken).ConfigureAwait(false);
            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }

        File.Move(temporary, PointerPath(repo), overwrite: true);
    }

    internal static void DeleteWithSidecars(string path)
    {
        DeleteSidecars(path);
        File.Delete(path);
    }

    internal static void DeleteSidecars(string path)
    {
        File.Delete(path + "-wal");
        File.Delete(path + "-shm");
    }

    /// <summary>Deletes index files of the repo (exactly the index file pattern) that no pointer names, that are not the running or the interrupted build's file and that are older than 10 minutes. An interrupted build of any repo goes after 7 days: its repo may have left the profile.</summary>
    internal void Sweep(RepoName repo, DateTimeOffset now)
    {
        if (!Directory.Exists(Root))
        {
            return;
        }

        DropExpired(now);
        var pattern = IndexFilePattern(repo);
        var keep = new HashSet<string>(StringComparer.Ordinal);
        if (LiveUlid(repo) is { } live)
        {
            _ = keep.Add(live);
        }

        if (RecordedBuild(repo) is { } building)
        {
            _ = keep.Add(building);
        }

        if (InterruptedBuild(repo) is { } interrupted)
        {
            _ = keep.Add(interrupted);
        }

        foreach (var file in new DirectoryInfo(Root).EnumerateFiles($"{repo.Value}.*"))
        {
            var match = pattern.Match(file.Name);
            if (match.Success && !keep.Contains(match.Groups["ulid"].Value) && now - new DateTimeOffset(file.LastWriteTimeUtc) > _leftoverAge)
            {
                file.Delete();
            }
        }
    }

    internal void RecordBuild(RepoName repo, string ulid) => File.WriteAllText(BuildingPath(repo), ulid + "\n");

    internal void ClearBuild(RepoName repo, string ulid) => Clear(BuildingPath(repo), ulid);

    internal void RecordInterruptible(RepoName repo, string ulid) => File.WriteAllText(InterruptedPath(repo), ulid + "\n");

    internal void ClearInterruptible(RepoName repo, string ulid) => Clear(InterruptedPath(repo), ulid);

    /// <summary>The ULID of the build file to go on with, or null. A record that names the live index is one left by a death between the publish and its removal.</summary>
    internal string? InterruptedBuild(RepoName repo)
        => Recorded(InterruptedPath(repo)) is { } ulid && !string.Equals(ulid, LiveUlid(repo), StringComparison.Ordinal) ? ulid : null;

    internal void DropInterrupted(RepoName repo, string ulid)
    {
        DeleteWithSidecars(DbPath(repo, ulid));
        ClearInterruptible(repo, ulid);
    }

    /// <summary>Whether nothing was written to the build file for 7 days. A missing file is that old.</summary>
    internal static bool Expired(string path, DateTimeOffset now)
        => Age(path, now) > _interruptedAge && Age(path + "-wal", now) > _interruptedAge;

    private static TimeSpan Age(string path, DateTimeOffset now) => now - new DateTimeOffset(File.GetLastWriteTimeUtc(path));

    // A build never goes on with an expired file (SqliteIndexStore.OpenInterrupted), so this never deletes one that a running build uses.
    private void DropExpired(DateTimeOffset now)
    {
        foreach (var record in new DirectoryInfo(Root).EnumerateFiles("*" + InterruptedSuffix))
        {
            if (RepoName.TryFrom(record.Name[..^InterruptedSuffix.Length], out var repo) && InterruptedBuild(repo) is { } ulid && Expired(DbPath(repo, ulid), now))
            {
                DropInterrupted(repo, ulid);
            }
        }
    }

    /// <summary>The live ULID, or null when there is none or the pointer is unusable.</summary>
    internal string? LiveUlid(RepoName repo) => ReadPointer(repo) is { IsSuccess: true } pointer ? pointer.Value : null;

    private string? RecordedBuild(RepoName repo) => Recorded(BuildingPath(repo));

    private static void Clear(string record, string ulid)
    {
        if (string.Equals(Recorded(record), ulid, StringComparison.Ordinal))
        {
            File.Delete(record);
        }
    }

    private static string? Recorded(string record)
        => File.Exists(record) && File.ReadAllText(record).Trim() is { } text && Ulid.IsValid(text) ? text : null;

    private static Regex IndexFilePattern(RepoName repo)
        => new($"^{Regex.Escape(repo.Value)}\\.(?<ulid>[0-9A-HJKMNP-TV-Z]{{26}})\\.db(-wal|-shm)?$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    private static Error Damaged(string why) => CodeIndexErrors.IndexDamaged.With($"The index pointer is unusable: {why}.");
}
