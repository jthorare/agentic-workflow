using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Testing.Mate;

/// <summary>Sessions' terminals that remember what was typed and answer <see cref="Answer"/>.</summary>
public sealed class FakeSessionTyping : ISessionTyping
{
    /// <summary>What becomes of each line.</summary>
    public MateSend Answer { get; set; } = MateSend.Delivered;

    /// <summary>Which processes are in their session's pane now; all of them until a test says otherwise.</summary>
    public Func<string, int, bool> Holds { get; set; } = static (_, _) => true;

    /// <summary>Runs before a line is typed; a test looks at the receipts.</summary>
    public Action? Before { get; set; }

    /// <summary>Each typed line with its tmux session.</summary>
    public IList<(string Session, string Line)> Typed { get; } = [];

    /// <inheritdoc/>
    public ValueTask<bool> IsThere(string tmuxSession, int pid, long startTicks, CancellationToken cancellationToken) => ValueTask.FromResult(Holds(tmuxSession, pid));

    /// <inheritdoc/>
    public ValueTask<MateSend> Send(TypingTarget target, string line, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        Before?.Invoke();
        if (!Holds(target.TmuxSession, target.Pid))
        {
            return ValueTask.FromResult(MateSend.Refused);
        }

        if (Answer is not (MateSend.Refused or MateSend.Asking))
        {
            Typed.Add((target.TmuxSession, line));
        }

        return ValueTask.FromResult(Answer);
    }
}
