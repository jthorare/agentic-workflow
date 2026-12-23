using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Testing.Mate;

/// <summary>A Mate terminal that remembers what was typed and answers <see cref="Answer"/>.</summary>
public sealed class FakeMateTerminal : IMateTerminal
{
    /// <summary>What becomes of each line.</summary>
    public MateSend Answer { get; set; } = MateSend.Delivered;

    /// <summary>Which processes run in the Mate's terminal now; all of them until a test says otherwise.</summary>
    public Func<MateTarget, bool> Holds { get; set; } = static _ => true;

    /// <summary>Runs before a line is typed; a test looks at the receipts, or throws like a process that dies.</summary>
    public Action? Before { get; set; }

    /// <summary>Each typed line with its Rex block.</summary>
    public IList<(MateRexBlock? Rex, string Line)> Typed { get; } = [];

    /// <inheritdoc/>
    public ValueTask<bool> IsThere(MateTarget target, CancellationToken cancellationToken) => ValueTask.FromResult(Holds(target));

    /// <inheritdoc/>
    public ValueTask<MateSend> Send(MateTarget target, string line, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        Before?.Invoke();
        if (!Holds(target))
        {
            return ValueTask.FromResult(MateSend.Refused);
        }

        if (Answer is not (MateSend.Refused or MateSend.Asking))
        {
            Typed.Add((target.Rex, line));
        }

        return ValueTask.FromResult(Answer);
    }
}
