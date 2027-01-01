using System.Text.Json.Serialization;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host;

/// <summary>The JSON types of remote access (the mac team). A new one of this area goes here (issue 5664); SindriJson lists the context.</summary>
// Ph11: 'sindri remote connect|list|disconnect --json'
[JsonSerializable(typeof(Core.Tunnel.TunnelStatus))]
[JsonSerializable(typeof(Features.ListRemoteHosts.ListRemoteHostsResponse))]
[JsonSerializable(typeof(Features.DisconnectRemoteHost.DisconnectRemoteHostResponse))]
// boards PR 13: remote access
[JsonSerializable(typeof(Features.RemoteAccess.IssueSocketTicketResponse))]
[JsonSerializable(typeof(SocketTicketBody))]
[JsonSerializable(typeof(Features.RemoteAccess.RemoteStatusResponse))]
[JsonSerializable(typeof(Features.RemoteAccess.MintPairCodeResponse))]
[JsonSerializable(typeof(Features.RemoteAccess.RevokeDeviceRequest))]
[JsonSerializable(typeof(Features.RemoteAccess.RevokeDeviceResponse))]
[JsonSerializable(typeof(Features.RemoteAccess.RemoteSessionResponse))]
[JsonSerializable(typeof(Features.RemoteAccess.TurnRemoteOnRequest))]
[JsonSerializable(typeof(Features.RemoteAccess.TurnRemoteOffRequest))]
[JsonSerializable(typeof(Features.RemoteAccess.MintPairCodeRequest))]
[JsonSerializable(typeof(Features.RemoteAccess.PairDeviceRequest))]
[JsonSerializable(typeof(PairDeviceBody))]
[JsonSerializable(typeof(RemotePaired))]
[JsonSerializable(typeof(PushAddressBody)), JsonSerializable(typeof(PushAnswerBody))]
[JsonSerializable(typeof(Features.PhonePush.SetPushAddressRequest))]
[JsonSerializable(typeof(Features.PhonePush.ClearPushAddressRequest))]
[JsonSerializable(typeof(Features.PhonePush.PushAddressResponse))]
internal sealed partial class SindriRemoteJsonContext : JsonSerializerContext;
