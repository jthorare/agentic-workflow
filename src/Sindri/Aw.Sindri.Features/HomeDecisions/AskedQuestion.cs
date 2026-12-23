using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.NeedsYou;

namespace Aw.Sindri.Features.HomeDecisions;

/// <summary>A decision's workflow question as it is now.</summary>
/// <param name="Ref">Which run, node and loop item asks.</param>
/// <param name="Sequence">The question's version: the ledger sequence it was asked at.</param>
/// <param name="Payload">The question as the ledger holds it, or null when the ledger has no such event.</param>
/// <param name="Open">True while the needs-you view holds the question: not answered, and its node and run still going.</param>
internal sealed record AskedQuestion(WorkflowQuestionRef Ref, long Sequence, WorkflowQuestionPayload? Payload, bool Open);
