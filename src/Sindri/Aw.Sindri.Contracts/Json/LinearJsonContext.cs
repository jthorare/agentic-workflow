using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Json;

/// <summary>Wire types for Linear.</summary>
[JsonSerializable(typeof(Linear.LinearChangeApplied))]
[JsonSerializable(typeof(Linear.LinearChangeBody))]
[JsonSerializable(typeof(Linear.LinearChangeConflict))]
[JsonSerializable(typeof(Linear.LinearCommentBody))]
[JsonSerializable(typeof(Linear.LinearCommentPosted))]
[JsonSerializable(typeof(Linear.LinearConnectBody))]
[JsonSerializable(typeof(Linear.LinearConnected))]
[JsonSerializable(typeof(Linear.LinearConnection))]
[JsonSerializable(typeof(Linear.LinearCreateBody))]
[JsonSerializable(typeof(Linear.LinearCreated))]
[JsonSerializable(typeof(Linear.LinearDisconnected))]
[JsonSerializable(typeof(Linear.LinearIssueList))]
[JsonSerializable(typeof(Linear.LinearIssueOne))]
[JsonSerializable(typeof(Linear.LinearLookups))]
[JsonSerializable(typeof(Linear.LinearSince))]
[JsonSerializable(typeof(Linear.LinearTeamChoices))]
[JsonSerializable(typeof(Linear.LinearTeamsBody))]
[JsonSerializable(typeof(Linear.LinearTriageActBody))]
[JsonSerializable(typeof(Linear.LinearTriageActResult))]
[JsonSerializable(typeof(Linear.LinearTriageOnCall))]
[JsonSerializable(typeof(Linear.LinearTriageOnCallBody))]
[JsonSerializable(typeof(Linear.LinearTriageOnCallResult))]
[JsonSerializable(typeof(Linear.LinearTriageQueue))]
[JsonSerializable(typeof(Linear.LinearWriteEvent))]
[JsonSerializable(typeof(Linear.LinearWriteRateLimited))]
[JsonSerializable(typeof(Linear.LinearWriteUnknown))]
[JsonSerializable(typeof(Linear.LinearWriteUnknownRow))]
public sealed partial class LinearJsonContext : JsonSerializerContext;
