using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Json;

/// <summary>HTTP request and response bodies for Memory.</summary>
[JsonSerializable(typeof(Memory.Http.CreateMemoryRequest))]
[JsonSerializable(typeof(Memory.Http.CreateMemoryResponse))]
[JsonSerializable(typeof(Memory.Http.ForgetMemoryFactResponse))]
[JsonSerializable(typeof(Memory.Http.WriteMemoryFactBody))]
[JsonSerializable(typeof(Memory.Http.WriteMemoryFactResponse))]
public sealed partial class MemoryHttpJsonContext : JsonSerializerContext;
