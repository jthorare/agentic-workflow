using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>The runs made so far, with the last picture of each commit.</summary>
internal sealed class ProofRuns
{
    private readonly List<ProofRun> _runs = [];
    private readonly Dictionary<ProofSide, ReadOnlyMemory<byte>> _pictures = [];

    /// <summary>The runs, in the order they were made.</summary>
    internal IReadOnlyList<ProofRun> Runs => _runs;

    /// <summary>The last picture of each commit that has one.</summary>
    internal IReadOnlyDictionary<ProofSide, ReadOnlyMemory<byte>> Pictures => _pictures;

    /// <summary>Adds a run.</summary>
    /// <param name="run">The run.</param>
    /// <param name="picture">Its picture, or null.</param>
    internal void Add(ProofRun run, ReadOnlyMemory<byte>? picture)
    {
        _runs.Add(run);
        if (picture is { } png)
        {
            _pictures[run.Side] = png;
        }
    }
}
