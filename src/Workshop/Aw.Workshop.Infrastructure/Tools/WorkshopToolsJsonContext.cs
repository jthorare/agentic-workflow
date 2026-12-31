using System.Text.Json.Serialization;
using Aw.Workshop.Core;

namespace Aw.Workshop.Infrastructure.Tools;

/// <summary>Source-generated JSON context for Workshop tool state persistence.</summary>
[JsonSerializable(typeof(WorkshopToolsStateDocument))]
[JsonSerializable(typeof(WorkshopMapSnapshot))]
[JsonSerializable(typeof(WorkshopEvidenceItem))]
[JsonSerializable(typeof(WorkshopCapsuleItem))]
[JsonSerializable(typeof(WorkshopCompareSnapshot))]
[JsonSerializable(typeof(WorkshopCompareBranch))]
[JsonSerializable(typeof(WorkshopRunOperation))]
internal sealed partial class WorkshopToolsJsonContext : JsonSerializerContext;
