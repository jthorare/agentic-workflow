using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>One run in the list.</summary>
/// <param name="Id">The run.</param>
/// <param name="Revision">The revision it walked.</param>
/// <param name="Status">'queued', 'running', 'waiting', 'succeeded', 'failed' or 'cancelled'.</param>
/// <param name="Trigger">What started it: 'manual', 'schedule', 'cli' or 'agent' (a stored 'manual' trigger by a session is 'agent', by 'human:cli' is 'cli'); any other stored kind as it is.</param>
/// <param name="StartedAt">When it was recorded.</param>
/// <param name="EndedAt">When it ended, or null while it has not.</param>
/// <param name="Error">Why it failed, or null (all of it; <c>Result</c> is the one-line form).</param>
/// <param name="FailureSentence">A failed run's §6.1 sentence, naming the step by its title ("Check stopped: ..."); left out when the error has none (#3304).</param>
public sealed record WorkflowRunSummary(WorkflowRunId Id, int Revision, string Status, string Trigger, DateTimeOffset StartedAt, DateTimeOffset? EndedAt, string? Error,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? FailureSentence = null)
{
    public double? Seconds { get; init; }
    public string? Result { get; init; }
    public string? Outcome { get; init; }
    public string? Subject { get; init; }
}
