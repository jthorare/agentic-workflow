namespace Aw.Sindri.Core.Mate;

/// <summary>Types into the Mate's own terminal, in Rex or in tmux.</summary>
public interface IMateTerminal
{
    /// <summary>Types one line and Enter, once.</summary>
    /// <param name="rex">The Mate's Rex block, or null for its tmux session.</param>
    /// <param name="line">One line without control characters.</param>
    /// <param name="cancellationToken">Cancels the typing; a line that was started is then <see cref="MateSend.Uncertain"/>.</param>
    /// <returns>What became of it.</returns>
    public ValueTask<MateSend> Send(MateRexBlock? rex, string line, CancellationToken cancellationToken);
}
