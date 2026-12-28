using System.Text.Json.Serialization;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>The source-generated context for the workshop's files.</summary>
[JsonSerializable(typeof(WorkshopFile)), JsonSerializable(typeof(WorkshopApprovalsFile))]
internal sealed partial class WorkshopJsonContext : JsonSerializerContext;
