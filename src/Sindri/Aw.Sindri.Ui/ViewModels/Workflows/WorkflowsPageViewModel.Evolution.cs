using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

internal sealed partial class WorkflowsPageViewModel
{
    internal WindowPorts Evolution { get; init; } = WindowPorts.None;

    public string EvolutionText { get; } = Labels.Evolution;

    public bool HasEvolution => Evolution.EvolutionReport is not null;

    public string EvolutionNote { get; private set => Set(ref field, value); } = string.Empty;

    internal async Task OpenEvolution(CancellationToken cancellationToken)
    {
        var opened = Evolution.EvolutionReport is { } path && await Evolution.Launcher.OpenFile(path, cancellationToken).ConfigureAwait(true);
        EvolutionNote = opened ? string.Empty : Labels.EvolutionMissing;
    }
}
