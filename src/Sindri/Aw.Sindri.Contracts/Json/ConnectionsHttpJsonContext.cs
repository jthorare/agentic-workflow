using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Json;

/// <summary>HTTP request and response bodies for Connections.</summary>
[JsonSerializable(typeof(Connections.Http.AddConnectionRequest))]
[JsonSerializable(typeof(Connections.Http.AddConnectionResponse))]
[JsonSerializable(typeof(Connections.Http.GetConnectionResponse))]
[JsonSerializable(typeof(Connections.Http.ListConnectionsResponse))]
[JsonSerializable(typeof(Connections.Http.RemoveConnectionResponse))]
[JsonSerializable(typeof(Connections.RenameConnectionBody))]
[JsonSerializable(typeof(Connections.Http.RenameConnectionResponse))]
[JsonSerializable(typeof(Connections.Http.ReplaceConnectionKeyBody))]
[JsonSerializable(typeof(Connections.Http.ReplaceConnectionKeyResponse))]
[JsonSerializable(typeof(Connections.Http.SignInConnectionRequest))]
[JsonSerializable(typeof(Connections.Http.TestConnectionRequest))]
[JsonSerializable(typeof(Connections.Http.TestConnectionResponse))]
public sealed partial class ConnectionsHttpJsonContext : JsonSerializerContext;
