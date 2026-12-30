using System.Text.Json.Serialization;
using Aw.Sindri.Core.Workshop.Chaos;
using Aw.Sindri.Core.Workshop.Multiverse;
using Aw.Sindri.Core.Workshop.Personas;

namespace Aw.Sindri.Tests.Workshop;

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
