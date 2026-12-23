using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Testing.Mate;

/// <summary>A Mate terminal that remembers what was typed and answers <see cref="Answer"/>.</summary>
public sealed class FakeMateTerminal : IMateTerminal
{
    /// <summary>What becomes of each line.</summary>
    public MateSend Answer { get; set; } = MateSend.Delivered;

    /// <summary>Runs before a line is typed; a test looks at the receipts, or throws like a process that dies.</summary>
    public Action? Before { get; set; }

    /// <summary>Each typed line with its Rex block.</summary>
    public IList<(MateRexBlock? Rex, string Line)> Typed { get; } = [];

    /// <inheritdoc/>
    public ValueTask<MateSend> Send(MateRexBlock? rex, string line, CancellationToken cancellationToken)
    {
        Before?.Invoke();
        if (Answer is not (MateSend.Refused or MateSend.Asking))
        {
            Typed.Add((rex, line));
        }

        return ValueTask.FromResult(Answer);
    }
}
