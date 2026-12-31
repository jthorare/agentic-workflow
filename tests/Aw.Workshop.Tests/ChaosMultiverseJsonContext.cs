using System.Text.Json.Serialization;
using Aw.Workshop.Core.Chaos;
using Aw.Workshop.Core.Multiverse;
using Aw.Workshop.Core.Personas;

namespace Aw.Workshop.Tests;

/// <summary>Source-generated JSON context verifying AOT-safe round-trips for chaos, persona, and multiverse types.</summary>
[JsonSerializable(typeof(ChaosRuleId))]
[JsonSerializable(typeof(ChaosBarrierId))]
[JsonSerializable(typeof(ChaosRule))]
[JsonSerializable(typeof(PersonaId))]
[JsonSerializable(typeof(PersonaPartition))]
[JsonSerializable(typeof(MultiverseWorldId))]
[JsonSerializable(typeof(SemanticTestId))]
[JsonSerializable(typeof(SemanticTarget))]
[JsonSerializable(typeof(WorldDivergence))]
internal sealed partial class ChaosMultiverseJsonContext : JsonSerializerContext;
