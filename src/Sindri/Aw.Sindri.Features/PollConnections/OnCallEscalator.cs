using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Kernel.Ids;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Linear;
using Aw.Sindri.Core.Requests;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Features.PollConnections;

/// <summary>
/// Routes on-call Linear intake escalations (for example ambiguous destination repo across multiple profile repos, #5249)
/// to Needs You by appending a scrubbed 'request.filed' handback event to the ledger with a deterministic request ID
/// and idempotency key so retries after a delivery-store failure never create duplicate Needs You rows.
/// </summary>
internal sealed class OnCallEscalator(ILedgerStore ledger, EventFactory events, IIdGenerator ids, ITextScrubber scrubber)
{
    internal async ValueTask<Result<Unit>> Escalate(OnCallIntakeCandidate candidate, string reason, LeaseGrant grant, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(grant);
        var dedupKey = string.IsNullOrWhiteSpace(candidate.IssueRef)
            ? candidate.DeliveryKey
            : OnCallIntakeRules.IssueDeliveryKey(candidate.IssueRef);
        var requestId = DeterministicRequestId(dedupKey);
        var decisionId = DecisionId.New(ids);
        var commandId = CommandId.From(ids.NewId());
        var prompt = SafeText.CleanBlock(scrubber, BuildQuestion(candidate, reason), RequestRules.TextMax);
        var filed = new RequestFiled(commandId, requestId, decisionId, RequestKind.Handback, Item: null, Repo: null, prompt);
        var entry = events.Entry(EventTypes.RequestFiled, filed, $"{EventTypes.RequestFiled}:{requestId.Value}");
        var appended = await ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : Unit.Value;
    }

    private static RequestId DeterministicRequestId(string key) =>
        RequestId.From("REQ-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("oncall-escalation:" + key)).AsSpan(0, 16)));

    private static string BuildQuestion(OnCallIntakeCandidate candidate, string reason) =>
        $"On-call Linear triage needs a repo for {candidate.Identifier} (team {candidate.TeamKey}, {reason}): "
        + $"set boards.triage.defaultRepo or boards.triage.teamRepos[{candidate.TeamRef}], or start bug-to-pr from Projects > Triage.";
}
