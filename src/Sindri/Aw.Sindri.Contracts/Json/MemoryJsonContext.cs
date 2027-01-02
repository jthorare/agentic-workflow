using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Json;

/// <summary>Wire types for Memory.</summary>
[JsonSerializable(typeof(Memory.CreateMemoryBody))]
[JsonSerializable(typeof(Memory.MemoryCreated))]
[JsonSerializable(typeof(Memory.MemoryFactWritten))]
[JsonSerializable(typeof(Memory.MemoryForgotten))]
[JsonSerializable(typeof(Memory.MemoryList))]
[JsonSerializable(typeof(Memory.MemorySearchView))]
[JsonSerializable(typeof(Memory.WriteMemoryFactBody))]
public sealed partial class MemoryJsonContext : JsonSerializerContext;
