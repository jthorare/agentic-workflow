using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>
/// The tracked worktrees in one JSON file under the Sindri home ('&lt;home&gt;/worktrees/registry.json'), never in a repo. One writer at a time inside the process (a semaphore) and each write goes to a temp
/// file first and is moved over the old one, so a crash leaves the old file whole. A file that is missing, damaged or unreadable reads as unknown to <see cref="Known"/> and empty to <see cref="List"/>
/// (the folders on disk stay; 'worktree list' shows them as untracked). On writes and <see cref="ReadForWrite"/>, only a missing file is an empty registry: a damaged or unreadable file is refused with
/// SND-WT-009 naming its path and left untouched, and <see cref="Remove"/> on a missing file is a no-op without writing an empty file.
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

    private readonly record struct ReadOutcome(ReadKind Kind, List<ManagedWorktree>? Items, string? Detail);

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

    public async ValueTask<Result<IReadOnlyList<ManagedWorktree>>> ReadForWrite(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var loaded = ToWriteList(ReadFile());
            return loaded.IsSuccess
                ? Results.Success<IReadOnlyList<ManagedWorktree>>(loaded.Value)
                : Results.Failure<IReadOnlyList<ManagedWorktree>>(loaded.Error);
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    public async ValueTask<Result<Unit>> Add(ManagedWorktree worktree, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(worktree);
        return await Change(createIfMissing: true, list =>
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

    public async ValueTask<Result<Unit>> Remove(ManagedWorktree worktree, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(worktree);
        return await Change(createIfMissing: false, list => list.RemoveAll(w => string.Equals(w.Ref, worktree.Ref, StringComparison.Ordinal)), cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<Unit>> Change(bool createIfMissing, Action<List<ManagedWorktree>> edit, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var read = ReadFile();
            if (read.Kind == ReadKind.Missing && !createIfMissing)
            {
                return Unit.Value;
            }

            var loaded = ToWriteList(read);
            if (loaded.IsError)
            {
                return loaded.Error;
            }

            var list = loaded.Value;
            edit(list);
            _ = Directory.CreateDirectory(Path.GetDirectoryName(file) ?? ".");
            var temp = file + ".tmp";
            await File.WriteAllBytesAsync(temp, AwJson.Serialize(new WorktreeRegistryFile(list), _json), cancellationToken).ConfigureAwait(false);
            File.Move(temp, file, overwrite: true);
            return Unit.Value;
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    private Result<List<ManagedWorktree>> ToWriteList(ReadOutcome read) => read.Kind switch
    {
        ReadKind.Ok => read.Items ?? [],
        ReadKind.Missing => new List<ManagedWorktree>(),
        ReadKind.Damaged => SindriErrors.WorktreeRegistryUnusable.With($"The worktree registry '{file}' is damaged and was left untouched: {read.Detail}"),
        ReadKind.Unreadable or _ => SindriErrors.WorktreeRegistryUnusable.With($"The worktree registry '{file}' could not be read and was left untouched: {read.Detail}"),
    };

    private ReadOutcome ReadFile()
    {
        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(file);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return new ReadOutcome(ReadKind.Missing, Items: null, Detail: null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new ReadOutcome(ReadKind.Unreadable, Items: null, e.Message);
        }

        var parsed = AwJson.Deserialize<WorktreeRegistryFile>(bytes, _json);
        return parsed.IsSuccess && parsed.Value is { Worktrees: { } worktrees } && !worktrees.Exists(static w => w is null)
            ? new ReadOutcome(ReadKind.Ok, [.. worktrees], Detail: null)
            : new ReadOutcome(ReadKind.Damaged, Items: null, parsed.IsError ? parsed.Error.Message : "worktrees is missing or holds a null entry");
    }
}
