using System.Text;
using Aw.Kernel;
using Aw.Meta.Core;
using Aw.Meta.Core.HookCosts;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Infrastructure.Files;

/// <summary>
/// IHookCostFiles over $AW_STATE_DIR/hook-costs/&lt;session&gt;.jsonl. Read only: the hooks append the lines. It reads regular files
/// only: a symlink is never followed, and a FIFO, socket or device shows length 0 and is left out like an empty file.
/// </summary>
/// <param name="directory">The hook-costs folder.</param>
internal sealed class DirectoryHookCostFiles(string directory) : IHookCostFiles
{
    private const string Extension = ".jsonl";

    // The writer stops a session file at 4 MiB; a file that grew past twice that is read up to here, and the cut shows as a cut-off line.
    private const int MaxBytes = 8 * 1024 * 1024;

    public ValueTask<Result<IReadOnlyList<HookCostFile>>> List(CancellationToken cancellationToken)
    {
        try
        {
            var folder = new DirectoryInfo(directory);
            IReadOnlyList<HookCostFile> files = folder.Exists
                ? [.. folder.EnumerateFiles("*" + Extension).Where(Usable).Select(static f => new HookCostFile(Path.GetFileNameWithoutExtension(f.Name), new DateTimeOffset(f.LastWriteTimeUtc)) { Size = f.Length }).OrderBy(static f => f.Session, StringComparer.Ordinal)]
                : [];
            return ValueTask.FromResult(Results.Success(files));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ValueTask.FromResult(Results.Failure<IReadOnlyList<HookCostFile>>(MetaErrors.HostUnreadable.With($"{directory}: {exception.Message}")));
        }
    }

    public async ValueTask<Result<string?>> Read(string session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        try
        {
            var file = new FileInfo(Path.Combine(directory, session + Extension));
            if (!HookCostSession.IsValid(session) || !file.Exists || !Usable(file))
            {
                return Results.Success<string?>(value: null);
            }

            var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 4096, useAsync: true);
            await using (stream.ConfigureAwait(false))
            {
                var buffer = new byte[(int)Math.Min(stream.Length, MaxBytes)];
                var read = await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
                return Encoding.UTF8.GetString(buffer, 0, read);
            }
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return Results.Success<string?>(value: null);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return MetaErrors.HostUnreadable.With($"{directory}/{session}{Extension}: {exception.Message}");
        }
    }

    private static bool Usable(FileInfo file) =>
        file.Name.EndsWith(Extension, StringComparison.Ordinal)
        && HookCostSession.IsValid(Path.GetFileNameWithoutExtension(file.Name))
        && file.LinkTarget is null
        && (file.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint | FileAttributes.Device)) == FileAttributes.None
        && file.Length > 0;
}
