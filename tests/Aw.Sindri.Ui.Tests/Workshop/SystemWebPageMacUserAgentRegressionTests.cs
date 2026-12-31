using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using Avalonia.Platform;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Desktop;

namespace Aw.Sindri.Ui.Tests.Workshop;

/// <summary>Integration regression tests for GH-7463: macOS WKWebView environment resolves host Safari Info.plist and configures a Safari user-agent token.</summary>
[Lane(TestLane.Integration)]
public sealed class SystemWebPageMacUserAgentRegressionTests
{
    [Fact]
    public void Mac_environment_sets_safari_user_agent_token_alongside_non_persistent_store()
    {
        var apple = (AppleWKWebViewEnvironmentRequestedEventArgs)RuntimeHelpers.GetUninitializedObject(
            typeof(AppleWKWebViewEnvironmentRequestedEventArgs));
        var onEnvironment = typeof(SystemWebPage).GetMethod(
            "OnEnvironment",
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);

        Assert.NotNull(onEnvironment);

        _ = onEnvironment.Invoke(obj: null, [null, apple]);

        Assert.True(apple.NonPersistentDataStore);
        Assert.Equal(MacWebViewUserAgent.Current, apple.ApplicationNameForUserAgent);
        Assert.False(string.IsNullOrWhiteSpace(apple.ApplicationNameForUserAgent));

        var match = MacWebViewUserAgentTests.TokenPattern.Match(apple.ApplicationNameForUserAgent);
        Assert.True(
            match.Success,
            $"Expected ApplicationNameForUserAgent to match 'Version/<major>.<minor> Safari/605.1.15', got '{apple.ApplicationNameForUserAgent}'.");

        var major = int.Parse(match.Groups["major"].Value, CultureInfo.InvariantCulture);
        Assert.True(
            major >= MacWebViewUserAgent.MinimumSupportedMajor,
            $"Expected Safari major version >= {MacWebViewUserAgent.MinimumSupportedMajor.ToString(CultureInfo.InvariantCulture)}, got {major.ToString(CultureInfo.InvariantCulture)}.");
    }

    [Fact]
    public void Current_resolves_host_safari_info_plist_version_on_macos()
    {
        if (!OperatingSystem.IsMacOS() || !File.Exists(MacWebViewUserAgent.SafariInfoPlistPath))
        {
            return;
        }

        var plistXml = File.ReadAllText(MacWebViewUserAgent.SafariInfoPlistPath);
        var shortVersion = MacWebViewUserAgent.ReadShortVersionFromPlist(plistXml);
        Assert.False(string.IsNullOrWhiteSpace(shortVersion));

        var parts = shortVersion.Trim().Split('.');
        Assert.True(parts.Length >= 2, $"Expected at least major.minor in Safari CFBundleShortVersionString, got '{shortVersion}'.");
        var major = int.Parse(parts[0], CultureInfo.InvariantCulture);
        var minor = int.Parse(parts[1], CultureInfo.InvariantCulture);
        Assert.True(major >= MacWebViewUserAgent.MinimumSupportedMajor);

        var expected = string.Create(CultureInfo.InvariantCulture, $"Version/{major}.{minor} Safari/{MacWebViewUserAgent.WebKitVersion}");
        Assert.Equal(expected, MacWebViewUserAgent.Current);
    }
}
