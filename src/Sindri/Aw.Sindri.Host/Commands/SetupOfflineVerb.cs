using Aw.Kernel.Services;
using Aw.Sindri.Contracts.Http;
using Aw.Sindri.Contracts.Workflows.Http;
using Aw.Sindri.Core;
using Aw.Sindri.Features.GetSetup;
using SetupState = Aw.Sindri.Contracts.Http.SetupState;

namespace Aw.Sindri.Host.Commands;

/// <summary>'setup [--json]' while no control plane runs (first-run spec decision 8): the steps, decided in this process. 'sindri' asks the control plane first and hands over only when none answers. Exit 1, as for any open step.</summary>
/// <param name="output">Where the verb writes.</param>
/// <param name="offline">The setup list without the control plane.</param>
internal sealed class SetupOfflineVerb(Output output, IService<GetSetupOfflineRequest, GetSetupResponse> offline)
{
    internal async Task<int> Run(string[] args, CancellationToken ct)
    {
        if (args is not ([] or ["--json"]))
        {
            return await output.Error(SindriErrors.InvalidInput.With("'setup' takes no argument but --json")).ConfigureAwait(false);
        }

        var steps = await offline.Handle(new GetSetupOfflineRequest(), ct).ConfigureAwait(false);
        if (steps.IsError)
        {
            return await output.Error(steps.Error).ConfigureAwait(false);
        }

        return args.Length > 0
            ? await output.Json(steps.Value, 1).ConfigureAwait(false)
            : await output.Text(SetupText.Render(Contract(steps.Value)), 1).ConfigureAwait(false);
    }

    private static IReadOnlyList<SetupStep> Contract(GetSetupResponse setup)
    {
        return [.. setup.Steps.Select(static step => new SetupStep(
            (SetupStepId)step.Id, step.Title, (SetupState)step.State, step.Why, step.Detail, Error: null, Action: null,
            step.Progress is { } progress ? new SetupProgress(progress.Done, progress.Total, progress.Unit) : null))];
    }
}
