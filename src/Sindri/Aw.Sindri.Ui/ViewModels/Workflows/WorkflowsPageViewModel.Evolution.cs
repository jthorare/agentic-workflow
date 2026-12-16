using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

internal sealed partial class WorkflowsPageViewModel
{
    internal WindowPorts Evolution { get; init; } = WindowPorts.None;

    public string EvolutionText { get; } = Labels.Evolution;

    public bool HasEvolution => Evolution.EvolutionReport is not null;

    public string EvolutionNote { get; private set => Set(ref field, value); } = string.Empty;

    private LinkLaunch EvolutionLaunch => field ??= new LinkLaunch(() => Evolution.Launcher);

    internal async Task OpenEvolution(CancellationToken cancellationToken)
    {
        if (Evolution.EvolutionReport is not { } path)
        {
            EvolutionNote = Labels.EvolutionMissing;
            return;
        }

        var opened = await EvolutionLaunch.OpenPath(path, cancellationToken).ConfigureAwait(true);
        EvolutionNote = opened ? string.Empty : Labels.EvolutionMissing;
    }
}
