using System.Text.Json.Serialization;

namespace Aw.Workshop.Infrastructure;

/// <summary>The source-generated context for the workshop's files.</summary>
[JsonSerializable(typeof(WorkshopFile)), JsonSerializable(typeof(WorkshopApprovalsFile)), JsonSerializable(typeof(WorkshopRunRecord))]
internal sealed partial class WorkshopJsonContext : JsonSerializerContext;
