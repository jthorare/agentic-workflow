using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Json;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>Who is calling (API spec §4.2); written as its lower-case name.</summary>
[JsonConverter(typeof(StrictEnumConverter<CallerClass>))]
public enum CallerClass
{
    /// <summary>The owner: the CLI at a terminal with no agent signal, or the app (X-Sindri-Caller: human with the per-start token).</summary>
    [JsonStringEnumMemberName("human")]
    Human,

    /// <summary>An agent session, a script or a fetch tool: the safe default when the header is missing.</summary>
    [JsonStringEnumMemberName("session")]
    Session,

    /// <summary>An in-process caller (the host, the scheduler, the engine), never over HTTP.</summary>
    [JsonStringEnumMemberName("service")]
    Service,

    /// <summary>
    /// A paired device on the remote port (boards PR 13, D10): the owner, away from the keyboard, proven by an unrevoked device token and by nothing else.
    /// It runs only the commands on <c>Remote.RemoteScope</c>'s allow list, and it is never the owner at the keyboard: <c>OwnerCaller.Refusal</c> refuses it.
    /// </summary>
    [JsonStringEnumMemberName("remoteHuman")]
    RemoteHuman,
}
