namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The Restart Sindri button state a page binds on an unreadable answer: fed by the shell's <c>SindriStartViewModel</c> without referencing Shell.</summary>
internal sealed class PageRestart : ObservableObject
{
    /// <summary>Raised when Restart Sindri is pressed; the shell runs its restart flow.</summary>
    internal event EventHandler? Requested;

    /// <summary>"Restart Sindri": the button's label.</summary>
    public string Text { get; } = Labels.RestartSindri;

    /// <summary>True when the host can start Sindri, so Restart Sindri shows.</summary>
    public bool CanShow { get; private set => Set(ref field, value); }

    /// <summary>False while a restart is already in flight.</summary>
    public bool CanRestart { get; private set => Set(ref field, value); } = true;

    /// <summary>Why the last restart didn't happen; empty otherwise.</summary>
    public string Problem { get; private set { Set(ref field, value); OnChanged(nameof(HasProblem)); } } = string.Empty;

    /// <summary>True when <see cref="Problem"/> has words.</summary>
    public bool HasProblem => Problem.Length > 0;

    /// <summary>Asks the shell to restart Sindri.</summary>
    internal void Request() => Requested?.Invoke(this, EventArgs.Empty);

    /// <summary>Copies the shell's restart button state.</summary>
    /// <param name="canStart">True when the host can start Sindri.</param>
    /// <param name="restarting">True while a restart is in flight.</param>
    /// <param name="problem">Why the last restart didn't happen; empty otherwise.</param>
    internal void Sync(bool canStart, bool restarting, string problem) => (CanShow, CanRestart, Problem) = (canStart, !restarting, problem);
}
