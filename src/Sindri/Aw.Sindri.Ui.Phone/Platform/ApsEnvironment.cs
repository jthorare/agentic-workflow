namespace Aw.Sindri.Ui.Phone.Platform;

/// <summary>Which of Apple's two notification services a build's address belongs to, as its provisioning profile says it.</summary>
#pragma warning disable MA0182 // why: only the iPhone head uses it, and that project builds on a Mac
internal static class ApsEnvironment
#pragma warning restore MA0182
{
    private const string Key = "<key>aps-environment</key>";
    private const string Open = "<string>";

    /// <summary>Reads the profile's text. A build from the App Store carries no profile, and it uses the production service.</summary>
    /// <param name="profile">The embedded profile, or null when the app has none.</param>
    /// <param name="simulator">Whether the app runs in a simulator, which uses the sandbox service.</param>
    /// <returns>'sandbox' or 'production'.</returns>
    internal static string Of(string? profile, bool simulator)
    {
        if (simulator)
        {
            return "sandbox";
        }

        var at = profile?.IndexOf(Key, StringComparison.Ordinal) ?? -1;
        if (at < 0)
        {
            return "production";
        }

        var rest = profile.AsSpan(at + Key.Length).TrimStart();
        return rest.StartsWith(Open + "development<", StringComparison.Ordinal) ? "sandbox" : "production";
    }
}
