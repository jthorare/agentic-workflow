namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>"Run again" and "Continue" on a card whose latest run failed (<see cref="BoardCardViewModel"/>, continued; issue 5976).</summary>
internal sealed partial class BoardCardViewModel
{
    /// <summary>True when the panel offers "Run again" from the failed step.</summary>
    public bool CanRerun { get; }

    /// <summary>True when the panel also offers "Continue": the step's session was lost or interrupted.</summary>
    public bool CanContinue { get; }

    /// <summary>The "Run again" button's accessible name.</summary>
    public string RerunName { get; } = string.Empty;

    /// <summary>The "Continue" button's accessible name.</summary>
    public string ContinueName { get; } = string.Empty;

    /// <summary>What the panel says from a press until the board shows the new run.</summary>
    public string RerunStatusText { get; } = string.Empty;

    /// <summary>True when the two buttons can be pressed.</summary>
    public bool CanPressRerun { get; }

    /// <summary>Runs the failed run again from its failed step.</summary>
    /// <param name="carryOn">True to continue the step on its saved branch, false to start it over.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that ends when the answer is shown.</returns>
    internal Task RerunFailedStep(bool carryOn, CancellationToken cancellationToken) =>
        throw new NotSupportedException($"{Id}: {carryOn} {cancellationToken.IsCancellationRequested}");
}
