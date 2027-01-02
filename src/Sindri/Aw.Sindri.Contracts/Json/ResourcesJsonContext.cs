using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Json;

/// <summary>Wire types for Resources.</summary>
[JsonSerializable(typeof(Resources.PurgeResourcesBody))]
[JsonSerializable(typeof(Resources.PurgeResourcesResult))]
[JsonSerializable(typeof(Resources.ResourceList))]
public sealed partial class ResourcesJsonContext : JsonSerializerContext;
