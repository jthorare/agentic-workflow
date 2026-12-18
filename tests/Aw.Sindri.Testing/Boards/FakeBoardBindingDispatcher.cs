using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Testing.Boards;

/// <summary>In-memory <see cref="IBoardBindingDispatcher"/> test double with dedupe, hands-off refusal, and outcome tracking. Passes <see cref="BoardBindingDispatcherContract"/>.</summary>
public sealed class FakeBoardBindingDispatcher : IBoardBindingDispatcher
{
    private readonly Lock _gate = new();
    private readonly HashSet<string> _dispatchedKeys = new(StringComparer.Ordinal);
    private readonly HashSet<BoardCardId> _handsOff = [];
    private readonly List<BoardBindingTransition> _transitions = [];
    private readonly List<(BoardCardId Card, BoardBindingId Binding, bool Succeeded)> _outcomes = [];
    private int _nextOccurrence = 1;

    /// <summary>Gets or sets whether transitions match a bound workflow (default true).</summary>
    public bool HasMatchingBinding { get; set; } = true;

    /// <summary>Gets or sets whether <see cref="ApplyOutcome"/> moves the card when <c language="text">succeeded</c> is true (default false, matching AutoMove off).</summary>
    public bool AutoMoveEnabled { get; set; }

    /// <summary>Gets or sets an optional fault returned by <see cref="DispatchTransition"/>.</summary>
    public Error? DispatchFault { get; set; }

    /// <summary>Gets the recorded transitions in order.</summary>
    public IReadOnlyList<BoardBindingTransition> Transitions
    {
        get
        {
            lock (_gate)
            {
                return [.. _transitions];
            }
        }
    }

    /// <summary>Gets the recorded outcome callbacks in order.</summary>
    public IReadOnlyList<(BoardCardId Card, BoardBindingId Binding, bool Succeeded)> Outcomes
    {
        get
        {
            lock (_gate)
            {
                return [.. _outcomes];
            }
        }
    }

    /// <summary>Marks or unmarks <paramref name="card"/> as hands-off.</summary>
    /// <param name="card">The card id.</param>
    /// <param name="handsOff">Whether hands-off is enabled.</param>
    public void SetHandsOff(BoardCardId card, bool handsOff)
    {
        lock (_gate)
        {
            _ = handsOff ? _handsOff.Add(card) : _handsOff.Remove(card);
        }
    }

    /// <inheritdoc />
    public ValueTask<Result<IReadOnlyList<WorkflowRunId>>> DispatchTransition(BoardBindingTransition transition, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(transition);
        if (DispatchFault is { } fault)
        {
            return ValueTask.FromResult<Result<IReadOnlyList<WorkflowRunId>>>(fault);
        }

        lock (_gate)
        {
            _transitions.Add(transition);
            if (!HasMatchingBinding || _handsOff.Contains(transition.Card))
            {
                return ValueTask.FromResult(Results.Success<IReadOnlyList<WorkflowRunId>>([]));
            }

            var dedupeKey = string.Create(CultureInfo.InvariantCulture, $"{transition.Card.Value}:{transition.ExpectedVersion}:{transition.Event}:{transition.ToColumn}:{transition.ActionName}:{transition.RetryAttempt}");
            if (!_dispatchedKeys.Add(dedupeKey))
            {
                return ValueTask.FromResult(Results.Success<IReadOnlyList<WorkflowRunId>>([]));
            }

            var run = WorkflowRunId.Of(WorkflowSlug.From("bound-workflow"), 1, _nextOccurrence++);
            return ValueTask.FromResult(Results.Success<IReadOnlyList<WorkflowRunId>>([run]));
        }
    }

    /// <inheritdoc />
    public ValueTask<Result<bool>> ApplyOutcome(BoardCardId card, BoardBindingId binding, bool succeeded, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            _outcomes.Add((card, binding, succeeded));
            if (!succeeded)
            {
                return ValueTask.FromResult(Results.Success(value: false));
            }

            if (_handsOff.Contains(card))
            {
                return ValueTask.FromResult<Result<bool>>(SindriErrors.CardHandsOff.With($"Card {card.Value} is hands-off."));
            }

            return ValueTask.FromResult(Results.Success(AutoMoveEnabled));
        }
    }
}
