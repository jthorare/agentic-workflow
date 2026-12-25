using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Profile;

/// <summary>The profile's top-level 'notifications:' block (issue 3026). Left out of the canonical JSON when absent, so a profile without it keeps its hash.</summary>
/// <param name="Banners">Whether a banner says that something waits; absent is true.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record NotificationSettings([property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? Banners = null)
{
    /// <summary>The key <c language="shell">sindri profile set</c> takes.</summary>
    public const string BannersKey = "notifications.banners";

    /// <summary>Whether banners are on; an absent block or key is on.</summary>
    /// <param name="settings">The profile's block, or null.</param>
    /// <returns>False only when 'notifications.banners' is false.</returns>
    public static bool ShowsBanners(NotificationSettings? settings) => settings?.Banners != false;
}
