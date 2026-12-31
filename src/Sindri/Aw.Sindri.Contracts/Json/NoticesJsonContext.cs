using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Json;

/// <summary>Wire types for Notices.</summary>
[JsonSerializable(typeof(Notices.ClearNoticesBody))]
[JsonSerializable(typeof(Notices.NoticesCleared))]
public sealed partial class NoticesJsonContext : JsonSerializerContext;
