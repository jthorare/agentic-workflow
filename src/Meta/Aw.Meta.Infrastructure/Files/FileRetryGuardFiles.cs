using Aw.Kernel;
using Aw.Meta.Core;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Infrastructure.Files;

/// <summary>IRetryGuardFiles over $AW_STATE_DIR/retry-guard/&lt;session&gt;.json. Read only: the retry guard's hooks write the files, each by renaming a whole file into place, so a read never sees half a file.</summary>
/// <param name="directory">The retry-guard folder.</param>
internal sealed class FileRetryGuardFiles(string directory) : IRetryGuardFiles
{
    public async ValueTask<Result<string?>> Read(string session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.Length == 0 || session.Contains('/', StringComparison.Ordinal) || session.Contains('\\', StringComparison.Ordinal) || session.StartsWith('.'))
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
