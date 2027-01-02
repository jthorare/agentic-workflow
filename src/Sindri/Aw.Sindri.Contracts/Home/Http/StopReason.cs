using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>Why the control plane stopped; written as its lower-case name ('stop', 'signal', 'port-in-use', 'listen-failed').</summary>
[JsonConverter(typeof(StrictEnumConverter<StopReason>))]
public enum StopReason
{
    /// <summary>A client asked ('sindri stop').</summary>
    [JsonStringEnumMemberName("stop")]
    Stop,

    /// <summary>SIGTERM or SIGINT.</summary>
    [JsonStringEnumMemberName("signal")]
    Signal,

    /// <summary>The API port was taken, so it stopped right after taking the lease.</summary>
    [JsonStringEnumMemberName("port-in-use")]
    PortInUse,

    /// <summary>The host failed to start listening for another reason (a hosted service refused to start), so it stopped right after taking the lease.</summary>
    [JsonStringEnumMemberName("listen-failed")]
    ListenFailed,
}
