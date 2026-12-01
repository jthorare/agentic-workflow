using Aw.Kernel;
using Aw.Meta.Core;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Infrastructure.Files;

/// <summary>IRetryGuardFiles over $AW_STATE_DIR/retry-guard/&lt;session&gt;.json. Read only: the retry guard's hooks write the files, each by renaming a whole file into place, so a read never sees half a file.</summary>
/// <param name="directory">The retry-guard folder.</param>
/// <param name="feedDirectory">The problem-feed folder: one subfolder per producer, each with &lt;session&gt;.json files.</param>
internal sealed class FileRetryGuardFiles(string directory, string feedDirectory) : IRetryGuardFiles
{
    public async ValueTask<Result<IReadOnlyList<ProblemFeedFile>>> ReadFeeds(string session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!IsFileId(session) || !Directory.Exists(feedDirectory))
        {
            return Results.Success<IReadOnlyList<ProblemFeedFile>>([]);
        }

        var found = new List<ProblemFeedFile>();
        try
        {
            foreach (var producer in Directory.EnumerateDirectories(feedDirectory).Order(StringComparer.Ordinal))
            {
                var path = Path.Combine(producer, session + ".json");
                if (!File.Exists(path) && !Directory.Exists(path))
                {
                    continue;
                }

                found.Add(new ProblemFeedFile(Path.GetFileName(producer), await ReadOrNull(path, cancellationToken).ConfigureAwait(false)));
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return MetaErrors.LogUnreadable.With(exception.Message);
        }

        return found;
    }

    private static bool IsFileId(string session) =>
        session.Length != 0 && !session.Contains('/', StringComparison.Ordinal) && !session.Contains('\\', StringComparison.Ordinal) && !session.StartsWith('.');

    // A feed file that is there and cannot be opened reads as null text: its producer's remembered problems stay open.
    private static async Task<string?> ReadOrNull(string path, CancellationToken cancellationToken)
    {
        try
        {
            return await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public async ValueTask<Result<string?>> Read(string session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!IsFileId(session))
        {
            return Results.Success<string?>(value: null);   // not a session id the hooks write a file for
        }

        try
        {
            return await File.ReadAllTextAsync(Path.Combine(directory, session + ".json"), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return Results.Success<string?>(value: null);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return MetaErrors.LogUnreadable.With(exception.Message);
        }
    }
}
