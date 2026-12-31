using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Json;

/// <summary>HTTP request and response bodies for Resources.</summary>
[JsonSerializable(typeof(Resources.Http.LimitHitBody))]
[JsonSerializable(typeof(Resources.Http.ListResourcesResponse))]
[JsonSerializable(typeof(Resources.Http.PurgeResourcesRequest))]
[JsonSerializable(typeof(Resources.Http.PurgeResourcesResponse))]
[JsonSerializable(typeof(Resources.Http.RecordLimitHitResponse))]
public sealed partial class ResourcesHttpJsonContext : JsonSerializerContext;
