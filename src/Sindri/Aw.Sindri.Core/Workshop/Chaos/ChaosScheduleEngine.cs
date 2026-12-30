using System.Globalization;
using Aw.Kernel;

namespace Aw.Sindri.Core.Workshop.Chaos;

/// <summary>
/// Deterministic bounded-queue chaos scheduler with D5 trust enforcement, named barrier release, and clean cancellation.
/// </summary>
public sealed class ChaosScheduleEngine : IChaosScheduleEngine
{
    /// <summary>Default maximum number of simultaneously held requests across all barriers.</summary>
    public const int DefaultMaxQueueDepth = 64;

    /// <summary>Default maximum number of simultaneously active chaos rules.</summary>
    public const int DefaultMaxRules = 64;

    private readonly Lock _gate = new();
    private readonly List<ChaosRule> _rules = [];
    private readonly LinkedList<HeldWaiter> _held = new();
    private readonly TimeProvider _clock;
    private readonly TrustPolicy _policy;
    private readonly int _maxQueueDepth;
    private readonly int _maxRules;

    /// <summary>Creates a deterministic chaos scheduler.</summary>
    /// <param name="clock">Injected time provider for deterministic delays.</param>
    /// <param name="policy">Trust policy for origin classification and Uncovered tagging.</param>
    /// <param name="maxQueueDepth">Bounded maximum number of held waiters.</param>
    /// <param name="maxRules">Maximum active rule count.</param>
    public ChaosScheduleEngine(
        TimeProvider clock,
        TrustPolicy? policy = null,
        int maxQueueDepth = DefaultMaxQueueDepth,
        int maxRules = DefaultMaxRules)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxQueueDepth, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxRules, 1);

        _clock = clock;
        _policy = policy ?? TrustPolicy.Empty;
        _maxQueueDepth = maxQueueDepth;
        _maxRules = maxRules;
    }

    /// <inheritdoc />
    public int HeldCount
    {
        get
        {
            lock (_gate)
            {
                return _held.Count;
            }
        }
    }

    /// <inheritdoc />
    public Result<ChaosRule> AddRule(ChaosRule rule, UrlTrustTier tier)
    {
        var check = ChaosTrustGuard.CheckRule(tier, rule);
        if (check.IsError)
        {
            return check;
        }

        lock (_gate)
        {
            if (_rules.Exists(existing => existing.Id == rule.Id))
            {
                return ChaosErrors.DuplicateRule.With($"Chaos rule '{rule.Id.Value}' is already active.");
            }

            if (_rules.Count >= _maxRules)
            {
                return ChaosErrors.RuleLimitReached.With(
                    string.Create(CultureInfo.InvariantCulture, $"Cannot exceed {_maxRules} active chaos rules."));
            }

            _rules.Add(rule);
            return rule;
        }
    }

    /// <inheritdoc />
    public bool RemoveRule(ChaosRuleId id)
    {
        lock (_gate)
        {
            var idx = _rules.FindIndex(r => r.Id == id);
            if (idx < 0)
            {
                return false;
            }

            _rules.RemoveAt(idx);
            return true;
        }
    }

    /// <inheritdoc />
    public void ClearRules()
    {
        lock (_gate)
        {
            _rules.Clear();
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<ChaosRule> ListRules()
    {
        lock (_gate)
        {
            return [.. _rules];
        }
    }

    /// <inheritdoc />
    public int Release(ChaosBarrierId barrierId)
    {
        List<HeldWaiter> toRelease = [];
        lock (_gate)
        {
            var node = _held.First;
            while (node is not null)
            {
                var next = node.Next;
                if (node.Value.BarrierId == barrierId)
                {
                    toRelease.Add(node.Value);
                    _held.Remove(node);
                }

                node = next;
            }
        }

        var released = 0;
        foreach (var waiter in toRelease)
        {
            if (waiter.Signal.TrySetResult(true))
            {
                released++;
            }
        }

        return released;
    }

    /// <inheritdoc />
    public int ReleaseAll()
    {
        List<HeldWaiter> toRelease;
        lock (_gate)
        {
            toRelease = [.. _held];
            _held.Clear();
        }

        var released = 0;
        foreach (var waiter in toRelease)
        {
            if (waiter.Signal.TrySetResult(true))
            {
                released++;
            }
        }

        return released;
    }

    /// <inheritdoc />
    public async ValueTask<ChaosOutcome> EvaluateAsync(ChaosRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        var tag = ChaosTrustGuard.TagResource(request.Origin, _policy, request.RoutedThroughProxy);
        var matched = FindFirstMatch(request);
        if (matched is null)
        {
            return new ChaosOutcome(ChaosDisposition.PassThrough, tag.Tier, tag.Coverage);
        }

        var runtimeTrust = ChaosTrustGuard.CheckRule(tag.Tier, matched);
        if (runtimeTrust.IsError)
        {
            return new ChaosOutcome(
                ChaosDisposition.Refused,
                tag.Tier,
                tag.Coverage,
                matched.Id,
                DeliveryCount: 0,
                RefusalReason: runtimeTrust.Error.Message);
        }

        return await ApplyRuleAsync(matched, tag, cancellationToken).ConfigureAwait(false);
    }

    private ChaosRule? FindFirstMatch(ChaosRequest request)
    {
        lock (_gate)
        {
            return _rules.FirstOrDefault(r => r.Matches(request.Method, request.Path));
        }
    }

    private async ValueTask<ChaosOutcome> ApplyRuleAsync(ChaosRule rule, ChaosResourceTag tag, CancellationToken cancellationToken) =>
        rule.Action switch
        {
            ChaosAction.Drop => new ChaosOutcome(ChaosDisposition.Dropped, tag.Tier, tag.Coverage, rule.Id, DeliveryCount: 0),
            ChaosAction.Duplicate => new ChaosOutcome(ChaosDisposition.Duplicated, tag.Tier, tag.Coverage, rule.Id, DeliveryCount: rule.DuplicateCount),
            ChaosAction.Delay => await ApplyDelayAsync(rule, tag, cancellationToken).ConfigureAwait(false),
            ChaosAction.HoldUntil => await ApplyHoldAsync(rule, tag, cancellationToken).ConfigureAwait(false),
            _ => new ChaosOutcome(ChaosDisposition.PassThrough, tag.Tier, tag.Coverage),
        };

    private async ValueTask<ChaosOutcome> ApplyDelayAsync(ChaosRule rule, ChaosResourceTag tag, CancellationToken cancellationToken)
    {
        if (rule.DelayMs > 0)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(rule.DelayMs), _clock, cancellationToken).ConfigureAwait(false);
        }

        return new ChaosOutcome(ChaosDisposition.Delayed, tag.Tier, tag.Coverage, rule.Id, DeliveryCount: 1, AppliedDelayMs: rule.DelayMs);
    }

    private async ValueTask<ChaosOutcome> ApplyHoldAsync(ChaosRule rule, ChaosResourceTag tag, CancellationToken cancellationToken)
    {
        var barrierId = rule.BarrierId!.Value; // why: ValidateStructure enforces BarrierId is non-null for HoldUntil rules.
        var waiter = new HeldWaiter(barrierId);
        LinkedListNode<HeldWaiter> node;

        lock (_gate)
        {
            if (_held.Count >= _maxQueueDepth)
            {
                return new ChaosOutcome(
                    ChaosDisposition.QueueFull,
                    tag.Tier,
                    tag.Coverage,
                    rule.Id,
                    DeliveryCount: 0,
                    RefusalReason: string.Create(CultureInfo.InvariantCulture, $"Bounded chaos hold queue is full ({_maxQueueDepth})."));
            }

            node = _held.AddLast(waiter);
        }

        var registration = cancellationToken.Register(
            state => CancelWaiter((LinkedListNode<HeldWaiter>)state!, cancellationToken), // why: state is always the node passed directly below.
            node);
        await using (registration.ConfigureAwait(false))
        {
            _ = await waiter.Signal.Task.ConfigureAwait(false);
        }

        return new ChaosOutcome(ChaosDisposition.HeldAndReleased, tag.Tier, tag.Coverage, rule.Id, DeliveryCount: 1);
    }

    private void CancelWaiter(LinkedListNode<HeldWaiter> node, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (node.List is not null)
            {
                _held.Remove(node);
            }
        }

        _ = node.Value.Signal.TrySetCanceled(cancellationToken);
    }

    private sealed class HeldWaiter(ChaosBarrierId barrierId)
    {
        public ChaosBarrierId BarrierId { get; } = barrierId;

        public TaskCompletionSource<bool> Signal { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
