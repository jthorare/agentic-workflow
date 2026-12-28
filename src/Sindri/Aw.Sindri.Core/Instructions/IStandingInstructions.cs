using Aw.Kernel;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Instructions;

/// <summary>Where the owner's standing instructions are kept. Not the profile: an agent session can write that. Only the owner's command writes here.</summary>
public interface IStandingInstructions
{
    /// <summary>The general text, and <paramref name="board"/>'s when one is named.</summary>
    /// <param name="board">The board, or null for the general text alone.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The texts; empty where none is set.</returns>
    public ValueTask<Result<StandingTexts>> Read(BoardId? board, CancellationToken cancellationToken);

    /// <summary>Replaces one text.</summary>
    /// <param name="board">The board whose text it is, or null for the general one.</param>
    /// <param name="text">The new text; empty takes it away.</param>
    /// <param name="baseVersion">The version of the text the new one was made from (<see cref="StandingTexts.VersionOf"/>), or null to replace whatever is there.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Nothing, or why it was not written: <see cref="StandingTexts.Stale"/> when the stored text has another version. The compare and the write are one step.</returns>
    public ValueTask<Result<Unit>> Write(BoardId? board, string text, string? baseVersion, CancellationToken cancellationToken);
}
