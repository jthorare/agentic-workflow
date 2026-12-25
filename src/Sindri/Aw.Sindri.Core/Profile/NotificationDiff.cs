namespace Aw.Sindri.Core.Profile;

/// <summary>The 'notifications:' key paths a profile sets, for the profile diff to compare. An absent key has no path, so adding one shows as a change.</summary>
internal static class NotificationDiff
{
    internal static IEnumerable<(string Key, string Value)> Keys(NotificationSettings? notifications) =>
        notifications?.Banners is { } banners ? [(NotificationSettings.BannersKey, banners ? "true" : "false")] : [];
}
