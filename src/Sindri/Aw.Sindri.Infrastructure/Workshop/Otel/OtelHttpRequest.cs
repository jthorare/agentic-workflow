namespace Aw.Sindri.Infrastructure.Workshop.Otel;

/// <summary>Parsed HTTP request line and headers for the loopback OTLP receiver.</summary>
internal sealed record OtelHttpRequest(string Method, string Path, IReadOnlyDictionary<string, string> Headers);
