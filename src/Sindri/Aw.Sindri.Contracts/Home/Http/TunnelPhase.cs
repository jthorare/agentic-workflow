using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>Where one host's tunnel stands, as the person sees it (tunnel design 7).</summary>
[JsonConverter(typeof(StrictEnumConverter<TunnelPhase>))]
public enum TunnelPhase
{
    /// <summary>No keeper runs for the host.</summary>
    [JsonStringEnumMemberName("disconnected")]
    Disconnected = 0,

    /// <summary>The first connect is under way.</summary>
    [JsonStringEnumMemberName("connecting")]
    Connecting = 1,

    /// <summary>ssh is up and the host answered through the tunnel.</summary>
    [JsonStringEnumMemberName("connected")]
    Connected = 2,

    /// <summary>The tunnel dropped and the keeper is making it again, with a wait between tries.</summary>
    [JsonStringEnumMemberName("reconnecting")]
    Reconnecting = 3,

    /// <summary>The keeper stopped on something only the person can fix: the reason says what.</summary>
    [JsonStringEnumMemberName("needsYou")]
    NeedsYou = 4,
}
