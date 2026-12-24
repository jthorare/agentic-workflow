using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Profile;

/// <summary>
/// The profile's top-level 'digest:' block (issue 5255): the daily digest of what changed and still needs someone, and the maintenance notes that stay quiet. Off until <paramref name="Enabled"/>
/// is true; while it is off every other key here is checked and does nothing. Left out of the canonical JSON when absent, so a profile without it keeps its hash.
/// </summary>
/// <param name="Enabled">Whether the digest is on; absent is off.</param>
/// <param name="Timezone">The IANA timezone the times below are read in; absent is the machine's own.</param>
/// <param name="At">The local time of the daily digest, 'HH:mm'; absent is 09:00.</param>
/// <param name="QuietHours">A local span with no digest, 'HH:mm-HH:mm', which may cross midnight: a digest due inside it is delivered when it ends. It holds nothing else back. Absent is none.</param>
/// <param name="Quiet">The workflow notes that raise no needs-you row, each '&lt;workflow&gt;/&lt;notify node&gt;'. The note stays on its run.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DigestSettings(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? Enabled = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Timezone = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? At = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? QuietHours = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? Quiet = null)
{
    /// <summary>Whether the profile turns the digest on; an absent block or key is off.</summary>
    /// <param name="settings">The profile's block, or null.</param>
    /// <returns>True when 'digest.enabled' is true.</returns>
    public static bool IsOn(DigestSettings? settings) => settings?.Enabled == true;
}
