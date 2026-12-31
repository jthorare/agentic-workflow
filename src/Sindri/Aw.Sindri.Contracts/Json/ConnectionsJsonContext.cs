using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Json;

/// <summary>Wire types for Connections.</summary>
[JsonSerializable(typeof(Connections.AddConnectionBody))]
[JsonSerializable(typeof(Connections.ConnectionAdded))]
[JsonSerializable(typeof(Connections.ConnectionKeyReplaced))]
[JsonSerializable(typeof(Connections.ConnectionList))]
[JsonSerializable(typeof(Connections.ConnectionOne))]
[JsonSerializable(typeof(Connections.ConnectionRemoved))]
[JsonSerializable(typeof(Connections.ConnectionRenamed))]
[JsonSerializable(typeof(Connections.ConnectionTested))]
[JsonSerializable(typeof(Connections.RenameConnectionBody))]
[JsonSerializable(typeof(Connections.ReplaceConnectionKeyBody))]
public sealed partial class ConnectionsJsonContext : JsonSerializerContext;
