using System.Collections.Concurrent;
using Aw.CodeIndex.Core.Values;

namespace Aw.CodeIndex.Infrastructure.Store;

// The files this process published, as it left them. A build copies such a file without checking it first: the check reads all of it, and the publish of the
// copy checks all of it again. Nothing of Sindri writes a published file. A person, another program of the same user or a failing disk could; size and time
// catch an ordinary write, and the check at the publish catches the rest. Held in memory, so after a crash or any restart the first build checks again.
internal sealed partial class IndexFiles
{
    private readonly ConcurrentDictionary<string, (long Length, DateTime Written)> _published = new(StringComparer.Ordinal);

    internal void RecordPublished(RepoName repo, string ulid)
    {
        var file = new FileInfo(DbPath(repo, ulid));
        _published[file.FullName] = (file.Length, file.LastWriteTimeUtc);
    }

    // Taken once: a build that publishes nothing leaves no record, so the next one checks the file.
    internal bool TakePublished(string path)
    {
        if (!_published.TryRemove(path, out var left))
        {
            return false;
        }

        var file = new FileInfo(path);
        return file.Length == left.Length && file.LastWriteTimeUtc == left.Written;
    }
}
