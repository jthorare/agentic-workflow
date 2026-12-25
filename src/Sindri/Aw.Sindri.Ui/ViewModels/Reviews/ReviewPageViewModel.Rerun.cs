namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>Running checks again (stub).</summary>
internal sealed partial class ReviewPageViewModel
{
    public bool CanRerun { get; }

    public string RerunText { get; } = string.Empty;

    internal Task RerunChecks(CancellationToken cancellationToken) => Task.FromResult(CanRerun);
}
