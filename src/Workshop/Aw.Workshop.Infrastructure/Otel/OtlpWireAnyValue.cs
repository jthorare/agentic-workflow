using System.Text.Json;

namespace Aw.Workshop.Infrastructure.Otel;

/// <summary>OTLP JSON AnyValue wire shape (stringValue, intValue, boolValue, doubleValue).</summary>
internal sealed record OtlpWireAnyValue(
    string? StringValue = null,
    JsonElement? IntValue = null,
    bool? BoolValue = null,
    double? DoubleValue = null);
