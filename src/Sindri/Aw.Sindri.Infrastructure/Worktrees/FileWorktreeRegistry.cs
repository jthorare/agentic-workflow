using Aw.Kernel.Json;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>
/// The tracked worktrees in one JSON file under the Sindri home ('&lt;home&gt;/worktrees/registry.json'), never in a repo. One writer at a time inside the process (a semaphore) and each write goes to a temp
/// file first and is moved over the old one, so a crash leaves the old file whole. A file that is missing or unreadable lists no worktrees (the folders on disk stay; 'worktree list' shows them as untracked).
/// </summary>
/// <param name="file">The registry file's path.</param>
internal sealed class FileWorktreeRegistry(string file) : IWorktreeRegistry, IDisposable
{
    private static readonly System.Text.Json.JsonSerializerOptions _json = AwJson.CreateOptions(WorktreeRegistryJsonContext.Default, indented: true);

    private readonly SemaphoreSlim _gate = new(1, 1);

    public void Dispose() => _gate.Dispose();

    public async ValueTask<IReadOnlyList<ManagedWorktree>> List(CancellationToken cancellationToken) => await Known(cancellationToken).ConfigureAwait(false) ?? [];

    public async ValueTask<IReadOnlyList<ManagedWorktree>?> Known(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return Read();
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
            var list = Read() ?? [];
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

    private List<ManagedWorktree>? Read()
    {
        try
        {
            var parsed = AwJson.Deserialize<WorktreeRegistryFile>(File.ReadAllBytes(file), _json);
            return parsed.IsSuccess ? [.. parsed.Value.Worktrees] : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;   // boundary: no file yet, or one that can't be read
        }
    }
}
