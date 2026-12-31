using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Json;

/// <summary>Wire types for Sessions.</summary>
[JsonSerializable(typeof(Sessions.AgentLastStartView))]
[JsonSerializable(typeof(Sessions.AgentStartedView))]
[JsonSerializable(typeof(Sessions.RemovedSessionWorktree))]
[JsonSerializable(typeof(Sessions.SessionList))]
[JsonSerializable(typeof(Sessions.SessionMessagesView))]
[JsonSerializable(typeof(Sessions.SessionView))]
[JsonSerializable(typeof(Sessions.StartAgentRequest))]
public sealed partial class SessionsJsonContext : JsonSerializerContext;
