using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.NeedsYou;

namespace Aw.Sindri.Core.DigestPlans;

/// <summary>
/// How one run of a recurring job ended, as the ledger has it (issue 5255): a background service, or a workflow that its schedule started. Only these can recover, since the next run does the same
/// job. A run started any other way works for its own card, pull request or person, so its failure stands by itself until its row leaves Home.
/// </summary>
/// <param name="Key">What ran: 'service:&lt;name&gt;' or 'workflow:&lt;slug&gt;' for the scheduled runs of a workflow.</param>
/// <param name="Ok">Whether it succeeded.</param>
/// <param name="Route">The deep link to what ran.</param>
/// <param name="At">When it ended.</param>
public sealed record DigestOutcome(string Key, bool Ok, string Route, DateTimeOffset At)
{
    private const string ServicePrefix = "service:";
    private const string WorkflowPrefix = "workflow:";

    /// <summary>The outcome of a background service's run.</summary>
    /// <param name="service">The service.</param>
    /// <param name="ok">Whether it succeeded.</param>
    /// <param name="at">When it ended.</param>
    /// <returns>The outcome.</returns>
    public static DigestOutcome OfService(ServiceName service, bool ok, DateTimeOffset at) => new(ServiceKey(service.Value), ok, NeedsYouRoutes.Service(service.Value), at);

    /// <summary>The outcome of a live workflow run.</summary>
    /// <param name="run">The run.</param>
    /// <param name="trigger">What started it, as JSON, or null when that is not known.</param>
    /// <param name="ok">Whether it succeeded.</param>
    /// <param name="at">When it ended.</param>
    /// <returns>The outcome, or null when a schedule did not start the run or nothing says what did.</returns>
    public static DigestOutcome? OfRun(WorkflowRunId run, string? trigger, bool ok, DateTimeOffset at) =>
        trigger is not null && IsSchedule(RunWords.Kind(trigger)) ? new DigestOutcome(WorkflowKey(run), ok, NeedsYouRoutes.WorkflowRun(run), at) : null;

    /// <summary>Whether a trigger's kind is a schedule's.</summary>
    internal static bool IsSchedule(string kind) => string.Equals(kind, "schedule", StringComparison.Ordinal);

    /// <summary>Whether a failure key is a recurring job's, which a later success can end.</summary>
    internal static bool CanRecover(string key) => key.StartsWith(ServicePrefix, StringComparison.Ordinal) || key.StartsWith(WorkflowPrefix, StringComparison.Ordinal);

    internal static string ServiceKey(string service) => ServicePrefix + service;

    internal static string WorkflowKey(WorkflowRunId run) => WorkflowPrefix + run.Value[..run.Value.IndexOf('@', StringComparison.Ordinal)];
}
