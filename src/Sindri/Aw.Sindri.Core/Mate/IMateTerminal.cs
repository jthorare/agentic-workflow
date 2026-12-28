namespace Aw.Sindri.Core.Mate;

/// <summary>Types into the Mate's own terminal, in Rex or in tmux.</summary>
public interface IMateTerminal
{
    /// <summary>Asks the terminal itself whether this very process runs in it now. A session of the same name on another tmux server, or a Mate that was replaced, doesn't count.</summary>
    /// <param name="target">The process and its terminal.</param>
    /// <param name="cancellationToken">Cancels the question.</param>
    /// <returns>True when it does; false when it doesn't or nobody can tell.</returns>
    public ValueTask<bool> IsThere(MateTarget target, CancellationToken cancellationToken);

    /// <summary>Types one line and Enter, once, and checks <see cref="IsThere"/> right before the text and before Enter.</summary>
    /// <param name="target">The process the line is for, and its terminal.</param>
    /// <param name="line">One line without control characters.</param>
    /// <param name="cancellationToken">Cancels the typing; a line that was started is then <see cref="MateSend.Uncertain"/>.</param>
    /// <returns>What became of it.</returns>
    public ValueTask<MateSend> Send(MateTarget target, string line, CancellationToken cancellationToken);
}
