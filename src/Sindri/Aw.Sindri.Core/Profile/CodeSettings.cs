using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Profile;

/// <summary>The 'index.code' keys (docs/csharp/sindri-profile.md): the code index as a whole, for the machine. A repo's 'index:' can't set them.</summary>
/// <param name="Enabled">False turns the code index off: no build and no embedding starts (default true).</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CodeSettings(bool? Enabled = null)
{
    /// <summary>Whether the profile turns the code index off ('index.code.enabled: false').</summary>
    /// <param name="profile">The profile, or null when there is none.</param>
    /// <returns>True only for an explicit false.</returns>
    public static bool Off(SindriProfile? profile) => profile?.Index?.Code?.Enabled == false;
}
