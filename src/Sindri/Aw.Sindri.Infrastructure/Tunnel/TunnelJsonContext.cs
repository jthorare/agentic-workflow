using System.Text.Json.Serialization;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Infrastructure.Tunnel;

/// <summary>The tunnel client's own wire and file records: the host's answers over ssh and through the tunnel, and 'host.json'.</summary>
[JsonSerializable(typeof(HostStatusWire))]
[JsonSerializable(typeof(PairCodeWire))]
[JsonSerializable(typeof(PairBodyWire))]
[JsonSerializable(typeof(PairedWire))]
[JsonSerializable(typeof(ReadyWire))]
[JsonSerializable(typeof(RemoteHostEntry))]
[JsonSerializable(typeof(ControlEndpoint))]
[JsonSerializable(typeof(Ping))]
internal sealed partial class TunnelJsonContext : JsonSerializerContext;
