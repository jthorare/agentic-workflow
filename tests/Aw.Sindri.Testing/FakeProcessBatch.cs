using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Testing;

/// <summary>Reads many processes of a <see cref="FakeProcessTable"/> at once; a process the table doesn't list has no entry. Kept honest by <see cref="ProcessBatchContract"/>.</summary>
/// <param name="table">The table.</param>
public sealed class FakeProcessBatch(FakeProcessTable table) : IProcessBatch
{
    /// <inheritdoc/>
    public IReadOnlyDictionary<int, string>? Cwds(IReadOnlyCollection<int> pids, CancellationToken cancellationToken) =>
        Listed(pids).Where(p => table.Cwd(p) is not null).ToDictionary(static p => p, p => table.Cwd(p) ?? string.Empty);

    /// <inheritdoc/>
    public IReadOnlyDictionary<int, IReadOnlyList<string>>? OpenFiles(IReadOnlyCollection<int> pids, CancellationToken cancellationToken) =>
        Listed(pids).ToDictionary(static p => p, table.OpenFiles);

    private IEnumerable<int> Listed(IReadOnlyCollection<int> pids)
    {
        var listed = table.Read(CancellationToken.None).Value.Select(static p => p.Pid).ToHashSet();
        return pids.Where(listed.Contains);
    }
}
