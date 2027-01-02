using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Json;

/// <summary>Wire types for Home.</summary>
[JsonSerializable(typeof(Home.DecisionActBody))]
[JsonSerializable(typeof(Home.DecisionActedView))]
public sealed partial class HomeJsonContext : JsonSerializerContext;
