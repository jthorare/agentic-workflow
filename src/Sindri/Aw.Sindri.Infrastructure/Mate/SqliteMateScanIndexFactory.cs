using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Mate;
using Microsoft.Data.Sqlite;

namespace Aw.Sindri.Infrastructure.Mate;

/// <summary>One owner-private SQLite file per scan under <paramref name="directory"/>, deleted when the scan is disposed.</summary>
/// <param name="directory">Where the files live; made 0700.</param>
/// <param name="maxBytes">The most one scan may allocate on disk.</param>
internal sealed class SqliteMateScanIndexFactory(string directory, long maxBytes = SqliteMateScanIndexFactory.DefaultMaxBytes) : IMateScanIndexFactory
{
    internal const long DefaultMaxBytes = 256L * 1024 * 1024;

    private const string Prefix = "scan-";

    public Result<IMateScanIndex> Open()
    {
        try
        {
            OwnerOnly.EnsureDirectory(directory);
            foreach (var abandoned in Directory.EnumerateFiles(directory, Prefix + "*"))
            {
                File.Delete(abandoned);   // why: the caller holds the one watch of this home, so no scan owns it
            }

            return new SqliteMateScanIndex(Path.Combine(directory, Prefix + Path.GetRandomFileName()), maxBytes);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SqliteException)
        {
            return SindriErrors.MateScanFailed.With(e.Message);
        }
    }
}
