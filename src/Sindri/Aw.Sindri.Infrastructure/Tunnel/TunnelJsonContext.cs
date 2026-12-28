using System.Text.Json.Serialization;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Infrastructure.Tunnel;

/// <summary>The tunnel client's file records: 'host.json' and 'control.json'.</summary>
[JsonSerializable(typeof(RemoteHostEntry))]
[JsonSerializable(typeof(ControlEndpoint))]
internal sealed partial class TunnelJsonContext : JsonSerializerContext;
