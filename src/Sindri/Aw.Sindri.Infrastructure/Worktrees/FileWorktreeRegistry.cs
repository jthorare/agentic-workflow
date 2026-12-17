using Aw.Kernel.Json;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>
/// The tracked worktrees in one JSON file under the Sindri home ('&lt;home&gt;/worktrees/registry.json'), never in a repo. One writer at a time inside the process (a semaphore) and each write goes to a temp
/// file first and is moved over the old one, so a crash leaves the old file whole. A file that is missing, damaged or unreadable reads as unknown to <see cref="Known"/> and empty to <see cref="List"/>
/// (the folders on disk stay; 'worktree list' shows them as untracked). On writes, only a missing file is an empty registry: a damaged or unreadable file is refused with its path and left untouched.
/// </summary>
/// <param name="file">The registry file's path.</param>
internal sealed class FileWorktreeRegistry(string file) : IWorktreeRegistry, IDisposable
{
    private enum ReadKind
    {
        Ok,
        Missing,
        Damaged,
        Unreadable,
    }

    private readonly record struct ReadOutcome(ReadKind Kind, List<ManagedWorktree>? Items, string? Detail, Exception? Cause);

    private static readonly System.Text.Json.JsonSerializerOptions _json = AwJson.CreateOptions(WorktreeRegistryJsonContext.Default, indented: true);

    private readonly SemaphoreSlim _gate = new(1, 1);

    public void Dispose() => _gate.Dispose();

    public async ValueTask<IReadOnlyList<ManagedWorktree>> List(CancellationToken cancellationToken) => await Known(cancellationToken).ConfigureAwait(false) ?? [];

    public async ValueTask<IReadOnlyList<ManagedWorktree>?> Known(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var read = ReadFile();
            return read.Kind == ReadKind.Ok ? read.Items : null;
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    public async ValueTask Add(ManagedWorktree worktree, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(worktree);
        await Change(list =>
        {
            var at = list.FindIndex(w => string.Equals(w.Ref, worktree.Ref, StringComparison.Ordinal));
            if (at >= 0)
            {
                list[at] = worktree;
            }
            else
            {
                list.Add(worktree);
            }
        }, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask Remove(ManagedWorktree worktree, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(worktree);
        await Change(list => list.RemoveAll(w => string.Equals(w.Ref, worktree.Ref, StringComparison.Ordinal)), cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask Change(Action<List<ManagedWorktree>> edit, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var list = ReadForWrite();
            edit(list);
            _ = Directory.CreateDirectory(Path.GetDirectoryName(file) ?? ".");
            var temp = file + ".tmp";
            await File.WriteAllBytesAsync(temp, AwJson.Serialize(new WorktreeRegistryFile(list), _json), cancellationToken).ConfigureAwait(false);
            File.Move(temp, file, overwrite: true);
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    private List<ManagedWorktree> ReadForWrite()
    {
        var read = ReadFile();
        return read.Kind switch
        {
            ReadKind.Ok => read.Items ?? [],
            ReadKind.Missing => [],
            ReadKind.Damaged => throw new InvalidDataException($"The worktree registry '{file}' is damaged and was left untouched: {read.Detail}"),
            ReadKind.Unreadable or _ => throw new IOException($"The worktree registry '{file}' could not be read and was left untouched: {read.Detail}", read.Cause),
        };
    }

    private ReadOutcome ReadFile()
    {
        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(file);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return new ReadOutcome(ReadKind.Missing, Items: null, Detail: null, Cause: null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new ReadOutcome(ReadKind.Unreadable, Items: null, e.Message, e);
        }

        var parsed = AwJson.Deserialize<WorktreeRegistryFile>(bytes, _json);
        return parsed.IsSuccess && parsed.Value.Worktrees is { } worktrees && !worktrees.Exists(static w => w is null)
            ? new ReadOutcome(ReadKind.Ok, [.. worktrees], Detail: null, Cause: null)
            : new ReadOutcome(ReadKind.Damaged, Items: null, parsed.IsError ? parsed.Error.Message : "worktrees is missing or holds a null entry", Cause: null);
    }
}
