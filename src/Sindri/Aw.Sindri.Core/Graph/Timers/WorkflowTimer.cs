using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Graph.Timers;

/// <summary>One agent timer (issue 5555): the node run it wakes and what to tell its agent.</summary>
public sealed class WorkflowTimer
{
    /// <summary>The state of a timer that has not fired.</summary>
    public const string Armed = "armed";

    /// <summary>The state of a fired timer not yet delivered.</summary>
    public const string Fired = "fired";

    /// <summary>The state of a timer typed into the live session.</summary>
    public const string Prompted = "prompted";

    /// <summary>The state of a timer that started the agent again.</summary>
    public const string Resumed = "resumed";

    /// <summary>The state of a timer that fired after its node or run ended.</summary>
    public const string Recorded = "recorded";

    /// <summary>The state of a timer that could not wake its agent.</summary>
    public const string Failed = "failed";

    /// <summary>The timer's id ('tmr_…'), made from the run, node, item and key.</summary>
    public required WorkflowTimerId Id { get; init; }

    /// <summary>The run.</summary>
    public required WorkflowRunId Run { get; init; }

    /// <summary>The node.</summary>
    public required NodeId Node { get; init; }

    /// <summary>The item's position, 0 outside a loop.</summary>
    public required int ItemIndex { get; init; }

    /// <summary>The caller's idempotency key.</summary>
    public required string Key { get; init; }

    /// <summary>What the agent is told when it fires.</summary>
    public required string Note { get; init; }

    /// <summary>When it fires.</summary>
    public required DateTimeOffset FireAt { get; init; }

    /// <summary>One of the state constants.</summary>
    public required string State { get; init; }

    /// <summary>The launch whose session the timer keeps open.</summary>
    public required LaunchId Launch { get; init; }

    /// <summary>Who armed it.</summary>
    public required string ArmedBy { get; init; }
}
