using System.Text.Json.Serialization;

namespace Aw.RemoteLink.Infrastructure.Http;

/// <summary>The JSON context of the calls through the forward; used only through 'AwJson.CreateOptions'.</summary>
[JsonSerializable(typeof(ReadyWire))]
[JsonSerializable(typeof(PairAsk))]
[JsonSerializable(typeof(PairedWire))]
[JsonSerializable(typeof(PingWire))]
[JsonSerializable(typeof(ForwardedProblemWire))]
internal sealed partial class ForwardedJsonContext : JsonSerializerContext;
