namespace Aw.Sindri.Core.Sessions;

/// <summary>
/// Reads one thing about many processes in one go. A table has it where a read starts a program: on macOS an lsof for one process takes as long as an lsof for
/// all of them, so one for each agent never ends inside a pass.
/// </summary>
public interface IProcessBatch
{
    /// <summary>The working directories of <paramref name="pids"/>.</summary>
    /// <param name="pids">The processes.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The directory of each process that has a readable one, or null when the read gave no answer at all.</returns>
    public IReadOnlyDictionary<int, string>? Cwds(IReadOnlyCollection<int> pids, CancellationToken cancellationToken);

    /// <summary>The targets of the open file links of <paramref name="pids"/>, each as <see cref="IProcessTable.OpenFiles"/> gives them.</summary>
    /// <param name="pids">The processes.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The paths of each process that has some, or null when the read gave no answer at all.</returns>
    public IReadOnlyDictionary<int, IReadOnlyList<string>>? OpenFiles(IReadOnlyCollection<int> pids, CancellationToken cancellationToken);
}
