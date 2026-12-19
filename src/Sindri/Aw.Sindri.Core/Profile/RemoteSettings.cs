using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Profile;

/// <summary>The profile's top-level 'remote:' block (issue 5561): remote access over an ssh tunnel. Left out of the canonical JSON when absent, so a profile without it keeps its hash.</summary>
/// <param name="StayAwake">Whether Sindri keeps this computer from idle sleep while the remote port is open and the computer is on power; absent is true.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RemoteSettings([property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? StayAwake = null)
{
    /// <summary>Whether the profile lets Sindri keep the computer awake; an absent block or key does.</summary>
    /// <param name="settings">The profile's block, or null.</param>
    /// <returns>False only when 'remote.stayAwake' is false.</returns>
    public static bool StaysAwake(RemoteSettings? settings) => settings?.StayAwake != false;
}
