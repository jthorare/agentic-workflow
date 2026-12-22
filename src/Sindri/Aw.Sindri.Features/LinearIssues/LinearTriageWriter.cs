using Aw.Context.Core.Engine;
using Aw.Context.Core.Facade;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Linear;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>
/// Pushes a triage state change to Linear when a write key is configured; returns Synced=false cleanly when Sindri has read-only Linear access
/// (SND-LINEAR-002), so local triage and seeded fixtures still work without breaking read-only setups.
/// </summary>
internal sealed class LinearTriageWriter(
    ILinearWriteGate gate,
    ILinearWriteScope scope,
    IContextEngine engine,
    IContextLinearWrites writes,
    ILinearWriteRecorder recorder)
{
    internal async ValueTask<Result<bool>> TryPushState(LinearIssueKey key, string action, string clientId, CancellationToken cancellationToken)
    {
        if (string.Equals(action, LinearTriageActionKind.Snooze, StringComparison.Ordinal))
        {
            return false;
        }

        var refusal = await gate.Refusal(key.Team, cancellationToken).ConfigureAwait(false);
        if (refusal is not null)
        {
            return string.Equals(refusal.Code, SindriErrors.LinearNoWriteKey.Code, StringComparison.Ordinal) ? false : refusal;
        }

        var owner = await scope.Write(cancellationToken).ConfigureAwait(false);
        if (owner.IsError)
        {
            return owner.Error;
        }

        var stateId = await TargetStateId(key.Team, action, owner.Value, cancellationToken).ConfigureAwait(false);
        if (stateId.IsError || stateId.Value is null)
        {
            return stateId.IsError ? stateId.Error : false;
        }

        return await SendState(key, stateId.Value.Value, owner.Value, clientId, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<ExternalId?>> TargetStateId(string team, string action, ContextScope owner, CancellationToken cancellationToken)
    {
        var lookups = await engine.IssueLookups(team, owner, cancellationToken).ConfigureAwait(false);
        if (lookups.IsError || lookups.Value is not { } teamLookups)
        {
            return lookups.IsError ? lookups.Error : Results.Success<ExternalId?>(value: null);
        }

        string[] preferred = string.Equals(action, LinearTriageActionKind.Decline, StringComparison.Ordinal)
            || string.Equals(action, LinearTriageActionKind.Duplicate, StringComparison.Ordinal)
            ? ["canceled"]
            : ["unstarted", "backlog"];
        foreach (var type in preferred)
        {
            if (teamLookups.States.FirstOrDefault(s => string.Equals(s.Type, type, StringComparison.OrdinalIgnoreCase)) is { } match)
            {
                return Results.Success<ExternalId?>(match.Id);
            }
        }

        return Results.Success<ExternalId?>(value: null);
    }

    private async ValueTask<Result<bool>> SendState(LinearIssueKey key, ExternalId stateId, ContextScope owner, string clientId, CancellationToken cancellationToken)
    {
        var change = new LinearIssueChange(StateId: LinearFieldChange.Set(stateId));
        var outcome = await writes.Change(key, change, owner, cancellationToken).ConfigureAwait(false);
        if (outcome.IsError)
        {
            return LinearWriteFailures.Of(outcome.Error);
        }

        if (outcome.Value is LinearWriteApplied or LinearWriteAppliedNotStored)
        {
            // why: Linear has the state change, so an error here would have the owner send the action again; and a caller that hangs up must not cancel the record of it (#5485). The recorder logs a failed record with the issue and the sender, so the miss has a trace
            _ = await recorder.Record(new LinearWrite(EventTypes.LinearIssueChanged, key.Team, key.ToString(), ClientId: null, "state"), CancellationToken.None).ConfigureAwait(false);
            return true;
        }

        return LinearWriteFailures.NoAnswer($"Linear didn't confirm the triage state change on {key} (fix: retry with the same client id)", clientId);
    }
}
