using Aw.Kernel;
using Aw.Sindri.Contracts.Reviews;
using Aw.Sindri.Ui.Api.Reviews;

namespace Aw.Sindri.Ui.Testing;

/// <summary>The custom review action call of the fake (#5525 R3): every send recorded, answered from the API's goldens.</summary>
internal sealed partial class FakeSindriApi
{
    private readonly List<(string Repo, int Number, ReviewActionSend Send)> _actionSends = [];

    /// <summary>POST .../action's answer: the "done" golden by default.</summary>
    public RouteAnswer ReviewActionAnswer { get; set; } = RouteAnswer.Api("reviews-action", "done");

    /// <summary>The actions the page asked to run, in order.</summary>
    public IReadOnlyList<(string Repo, int Number, ReviewActionSend Send)> ReviewActionSends { get { lock (_gate) { return [.. _actionSends]; } } }

    public Task<Result<ReviewActionRan>> RunReviewAction(Uri api, string repo, int number, ReviewActionSend send, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _actionSends.Add((repo, number, send));
        }

        return Task.FromResult(Answer<ReviewActionRan>(api, ReviewRoutes.Action(repo, number), ReviewActionAnswer));
    }
}
