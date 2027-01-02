using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Json;

/// <summary>Wire types for Setup.</summary>
[JsonSerializable(typeof(Setup.AddRepoRequest))]
[JsonSerializable(typeof(Setup.RegisterMcpRequest))]
[JsonSerializable(typeof(Setup.RepoScanEndView))]
[JsonSerializable(typeof(Setup.RepoScanLineView))]
[JsonSerializable(typeof(Setup.RepoScanRowView))]
[JsonSerializable(typeof(Setup.SetupView))]
public sealed partial class SetupJsonContext : JsonSerializerContext;
