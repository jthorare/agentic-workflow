using System.Collections.Concurrent;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Testing.Workflow;

/// <summary>The in-memory <see cref="IGraphLaunchRuns"/>: returns the recorded run for a launch, null for a recorded non-graph launch, and SND-LAUNCH-404 for an unrecorded launch. Passes <see cref="GraphLaunchRunsContract"/>.</summary>
public sealed class FakeGraphLaunchRuns : IGraphLaunchRuns
{
    private readonly ConcurrentDictionary<LaunchId, WorkflowRunId?> _runs = new();

    private readonly ConcurrentDictionary<LaunchId, string> _conversations = new();

    private readonly ConcurrentDictionary<LaunchId, BoardCardId> _cards = new();

    private readonly ConcurrentDictionary<LaunchId, bool> _known = new();

    /// <summary>Records <paramref name="launch"/> as the agent of <paramref name="card"/>.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="card">The card.</param>
    /// <param name="known">Whether Sindri itself knows the card from the launch.</param>
    public void Tie(LaunchId launch, BoardCardId card, bool known = true)
    {
        _cards[launch] = card;
        _known[launch] = known;
    }

    /// <inheritdoc/>
    public ValueTask<Result<BoardCardId?>> StampedCardOf(LaunchId launch, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Fault is { } fault ? (Result<BoardCardId?>)fault : Results.Success<BoardCardId?>(_known.GetValueOrDefault(launch) ? _cards[launch] : null));

    /// <inheritdoc/>
    public ValueTask<Result<BoardCardId?>> CardOf(LaunchId launch, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Fault is { } fault ? (Result<BoardCardId?>)fault : Results.Success<BoardCardId?>(_cards.TryGetValue(launch, out var card) ? card : null));

    /// <summary>Records that <paramref name="launch"/> runs the conversation <paramref name="session"/>.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="session">The conversation's session id.</param>
    public void Converse(LaunchId launch, string session) => _conversations[launch] = session;

    /// <inheritdoc/>
    public ValueTask<Result<string?>> ConversationOf(LaunchId launch, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Fault is { } fault ? (Result<string?>)fault : _conversations.GetValueOrDefault(launch));

    /// <summary>Gets or sets an error <see cref="RunOf"/> returns before reading recorded launches; null reads them.</summary>
    public Error? Fault { get; set; }

    /// <summary>Records <paramref name="launch"/> as started by <paramref name="run"/>, or by no graph run when <paramref name="run"/> is null.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="run">The graph run that launched it, or null for a non-graph launch.</param>
    public void Record(LaunchId launch, WorkflowRunId? run) => _runs[launch] = run;

    /// <summary>Removes <paramref name="launch"/> so <see cref="RunOf"/> treats it as unrecorded (SND-LAUNCH-404).</summary>
    /// <param name="launch">The launch.</param>
    public void Forget(LaunchId launch) => _ = _runs.TryRemove(launch, out _);

    /// <inheritdoc/>
    public ValueTask<Result<WorkflowRunId?>> RunOf(LaunchId launch, CancellationToken cancellationToken)
    {
        if (Fault is { } fault)
        {
            return ValueTask.FromResult<Result<WorkflowRunId?>>(fault);
        }

        return ValueTask.FromResult(_runs.TryGetValue(launch, out var run)
            ? (Result<WorkflowRunId?>)run
            : SindriErrors.LaunchNotFound.With($"nothing says yet what started '{launch.Value}', so the run it belongs to is unknown"));
    }
}
