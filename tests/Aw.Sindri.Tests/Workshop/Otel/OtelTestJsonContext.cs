using System.Text.Json.Serialization;
using Aw.Sindri.Core.Workshop.Otel;

namespace Aw.Sindri.Tests.Workshop.Otel;

[JsonSerializable(typeof(OtelTraceId))]
[JsonSerializable(typeof(OtelSpanId))]
[JsonSerializable(typeof(WorkshopSpan))]
[JsonSerializable(typeof(WorkshopXRayTrace))]
internal sealed partial class OtelTestJsonContext : JsonSerializerContext;
