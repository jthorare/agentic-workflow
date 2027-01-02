using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Json;

/// <summary>HTTP request and response bodies for Sessions.</summary>
[JsonSerializable(typeof(Sessions.Http.BindAgentRequest))]
[JsonSerializable(typeof(Sessions.Http.BindAgentResponse))]
[JsonSerializable(typeof(Sessions.Http.DisconnectRemoteHostResponse))]
[JsonSerializable(typeof(Sessions.Http.LaunchPickView))]
[JsonSerializable(typeof(Sessions.Http.LaunchPicks))]
[JsonSerializable(typeof(Sessions.Http.LaunchRequested))]
[JsonSerializable(typeof(Sessions.Http.LaunchView))]
[JsonSerializable(typeof(Sessions.Http.ListRemoteHostsResponse))]
[JsonSerializable(typeof(Sessions.Http.MintPairCodeResponse))]
[JsonSerializable(typeof(Sessions.Http.ProbeLaunchTargetsRequest))]
[JsonSerializable(typeof(Sessions.Http.RemoteDeviceView))]
[JsonSerializable(typeof(Sessions.Http.RemoteStatusResponse))]
[JsonSerializable(typeof(Sessions.Http.RemovedWorktree))]
[JsonSerializable(typeof(Sessions.Http.ReviveSessionRequest))]
[JsonSerializable(typeof(Sessions.Http.RevokeDeviceResponse))]
[JsonSerializable(typeof(Sessions.Http.SessionExitBody))]
[JsonSerializable(typeof(Sessions.Http.SessionExitResponse))]
[JsonSerializable(typeof(Sessions.Http.SessionHeartbeatBody))]
[JsonSerializable(typeof(Sessions.Http.SessionHeartbeatResponse))]
[JsonSerializable(typeof(Sessions.Http.SessionList))]
[JsonSerializable(typeof(Sessions.Http.SessionView))]
[JsonSerializable(typeof(Sessions.Http.StartSessionRequest))]
[JsonSerializable(typeof(Sessions.Http.StartedSession))]
public sealed partial class SessionsHttpJsonContext : JsonSerializerContext;
