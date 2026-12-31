using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Avalonia.Platform;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Desktop;

namespace Aw.Sindri.Ui.Tests.Workshop;

/// <summary>Regression test for GH-7463: macOS WKWebView environment must configure a Safari user-agent token.</summary>
[Lane(TestLane.Unit)]
public sealed partial class SystemWebPageMacUserAgentRegressionTests
{
    [GeneratedRegex(@"^Version/(?<major>\d+)\.(?<minor>\d+) Safari/605\.1\.15$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex SafariUserAgentTokenPattern { get; }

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
        Assert.False(string.IsNullOrWhiteSpace(apple.ApplicationNameForUserAgent));

        var match = SafariUserAgentTokenPattern.Match(apple.ApplicationNameForUserAgent);
        Assert.True(
            match.Success,
            $"Expected ApplicationNameForUserAgent to match 'Version/<major>.<minor> Safari/605.1.15', got '{apple.ApplicationNameForUserAgent}'.");

        var major = int.Parse(match.Groups["major"].Value, CultureInfo.InvariantCulture);
        Assert.True(
            major >= 17,
            $"Expected Safari major version >= 17, got {major.ToString(CultureInfo.InvariantCulture)}.");
    }
}
