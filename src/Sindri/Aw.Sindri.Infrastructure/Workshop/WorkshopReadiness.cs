using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>Probes a server step until it answers on its own port, and reports whether a ready run still holds its ports.</summary>
internal static class WorkshopReadiness
{
    private static readonly TimeSpan _askAgain = TimeSpan.FromMilliseconds(250);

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

        var open = live.FirstOrDefault(static s => s.Step.Open);
        return (WorkshopRunState.Ready, detail, open is null ? null : WorkshopAnswers.Address(views[open].Address, open.Port ?? 0, "/").AbsoluteUri);
    }

    /// <summary>Polls a server's HTTP readiness path until it answers &lt; 400 from its own process or <paramref name="limit"/> expires.</summary>
    /// <param name="step">The step to probe.</param>
    /// <param name="limit">The readiness timeout for this step.</param>
    /// <param name="listening">Checks which process owns the step's port.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="ct">Cancels probing when the run closes.</param>
    /// <returns>Null when ready, or a failure description.</returns>
    internal static async Task<string?> Wait(WorkshopLiveStep step, TimeSpan limit, Func<WorkshopLiveStep, WorkshopPortView> listening, TimeProvider clock, CancellationToken ct)
    {
        var (port, path) = (step.Port ?? 0, step.Step.Ready ?? "/");
        var began = clock.GetTimestamp();
        var view = listening(step);
        while (true)
        {
            var asked = view.Address;
            var status = await WorkshopAnswers.Status(WorkshopAnswers.Address(asked, port, path), ct).ConfigureAwait(false);
            view = listening(step);   // before and after the answer, so an answer counts only from the server itself
            if (view.Problem is { } wrong)
            {
                return wrong;
            }

            if (status < 400 && asked is not null && asked.Equals(view.Address))
            {
                return null;
            }

            if (clock.GetElapsedTime(began) >= limit)
            {
                return WorkshopPortView.Late(path, port, limit, status);
            }

            await Task.Delay(_askAgain, clock, ct).ConfigureAwait(false);
        }
    }
}
