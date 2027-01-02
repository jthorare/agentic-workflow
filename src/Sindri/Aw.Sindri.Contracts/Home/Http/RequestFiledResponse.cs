using Aw.Sindri.Contracts.Http;
using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>The filed request (U3-API-3): '{accepted:{commandId, sequence}, requestId, decisionId}'.</summary>
/// <param name="Accepted">The command and the ledger sequence of its 'request.filed'.</param>
/// <param name="RequestId">The new request.</param>
/// <param name="DecisionId">The decision that settles it.</param>
public sealed record RequestFiledResponse(CommandAccepted Accepted, RequestId RequestId, DecisionId DecisionId);
