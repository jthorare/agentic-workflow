using System.Text.Json.Serialization;
using Aw.Workshop.Core.Otel;

namespace Aw.Workshop.Tests.Otel;

[JsonSerializable(typeof(OtelTraceId))]
[JsonSerializable(typeof(OtelSpanId))]
[JsonSerializable(typeof(WorkshopSpan))]
[JsonSerializable(typeof(WorkshopXRayTrace))]
internal sealed partial class OtelTestJsonContext : JsonSerializerContext;
