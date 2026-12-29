using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>Whether a run that got ready still is, and the address of its page.</summary>
internal static class WorkshopReadiness
{
    /// <summary>A server that lost its port isn't ready until it has it again. A server without a view got ready just now, so the next look says it.</summary>
    /// <param name="live">The steps of the run.</param>
    /// <param name="views">Who has the port of each ready server now.</param>
    /// <param name="steps">The steps as they are shown; the one that lost its port is changed.</param>
    /// <param name="detail">The run's own detail.</param>
    /// <returns>The state, the detail and the address to show.</returns>
    internal static (WorkshopRunState State, string? Detail, string? Url) Of(IReadOnlyList<WorkshopLiveStep> live, Dictionary<WorkshopLiveStep, WorkshopPortView> views, List<WorkshopRunStep> steps, string? detail)
    {
        foreach (var (at, step) in live.Index().Where(static s => s.Item.Port is not null))
        {
            var view = views.GetValueOrDefault(step);
            if (view?.Address is null)
            {
                steps[at] = steps[at] with { State = WorkshopStepState.Running };
                return (WorkshopRunState.Starting, view is null ? null : $"step '{step.Step.Name}': {view.Problem ?? "Sindri can't tell now that the server itself has its port"}", null);
            }
        }

        var open = live.First(static s => s.Step.Open);
        return (WorkshopRunState.Ready, detail, WorkshopAnswers.Address(views[open].Address, open.Port ?? 0, "/").AbsoluteUri);
    }
}
