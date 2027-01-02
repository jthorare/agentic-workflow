using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Json;

/// <summary>Wire types for Quota.</summary>
[JsonSerializable(typeof(Quota.ExtraUsageDecisionBody))]
[JsonSerializable(typeof(Quota.ExtraUsageListView))]
[JsonSerializable(typeof(Quota.ExtraUsageView))]
public sealed partial class QuotaJsonContext : JsonSerializerContext;
