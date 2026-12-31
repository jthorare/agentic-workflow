using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Avalonia.Platform;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Desktop;

namespace Aw.Sindri.Ui.Tests.Workshop;

/// <summary>Unit tests for <see cref="MacWebViewUserAgent"/> and macOS <see cref="SystemWebPage"/> environment setup (issue 7463).</summary>
[Lane(TestLane.Unit)]
public sealed partial class MacWebViewUserAgentTests
{
    [GeneratedRegex(@"^Version/(?<major>\d+)\.(?<minor>\d+) Safari/605\.1\.15$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex TokenPattern { get; }

    [Fact]
    public void Default_token_matches_default_components_and_safari_format()
    {
        Assert.Equal("Version/18.3 Safari/605.1.15", MacWebViewUserAgent.Default);
        Assert.Equal(
            MacWebViewUserAgent.Default,
            MacWebViewUserAgent.Format(MacWebViewUserAgent.DefaultMajor, MacWebViewUserAgent.DefaultMinor));

        var match = TokenPattern.Match(MacWebViewUserAgent.Default);
        Assert.True(match.Success);
        Assert.True(int.Parse(match.Groups["major"].Value, CultureInfo.InvariantCulture) >= MacWebViewUserAgent.MinimumSupportedMajor);
    }

    [Theory]
    [InlineData("17.0", "Version/17.0 Safari/605.1.15")]
    [InlineData("17.6", "Version/17.6 Safari/605.1.15")]
    [InlineData("18.3", "Version/18.3 Safari/605.1.15")]
    [InlineData("18.3.1", "Version/18.3 Safari/605.1.15")]
    [InlineData("26.0.2", "Version/26.0 Safari/605.1.15")]
    [InlineData("  18.4  ", "Version/18.4 Safari/605.1.15")]
    [InlineData("\t19.2.5\r\n", "Version/19.2 Safari/605.1.15")]
    public void Format_accepts_valid_safari_versions_and_normalizes_to_major_minor(string input, string expected)
    {
        var actual = MacWebViewUserAgent.Format(input);

        Assert.Equal(expected, actual);
        Assert.Matches(TokenPattern, actual);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("16.6")]
    [InlineData("16.6.1")]
    [InlineData("0.0")]
    [InlineData("18")]
    [InlineData("18.")]
    [InlineData(".3")]
    [InlineData("18.3.")]
    [InlineData("18..3")]
    [InlineData("18.3.1.0")]
    [InlineData("-18.3")]
    [InlineData("+18.3")]
    [InlineData("18.-3")]
    [InlineData("18.+3")]
    [InlineData("18. 3")]
    [InlineData("18.3 beta")]
    [InlineData("Version/18.3")]
    [InlineData("Safari/605.1.15")]
    [InlineData("abc.def")]
    [InlineData("99999999999999999999.0")]
    [InlineData("١٨.٣")]
    public void Format_falls_back_to_default_on_missing_malformed_or_outdated_versions(string? input)
    {
        var actual = MacWebViewUserAgent.Format(input);

        Assert.Equal(MacWebViewUserAgent.Default, actual);
        Assert.Matches(TokenPattern, actual);
    }

    [Theory]
    [InlineData(17, 0, "Version/17.0 Safari/605.1.15")]
    [InlineData(18, 3, "Version/18.3 Safari/605.1.15")]
    [InlineData(26, 1, "Version/26.1 Safari/605.1.15")]
    [InlineData(16, 6, MacWebViewUserAgent.Default)]
    [InlineData(0, 0, MacWebViewUserAgent.Default)]
    [InlineData(-1, 3, MacWebViewUserAgent.Default)]
    [InlineData(18, -1, MacWebViewUserAgent.Default)]
    public void Format_numeric_overload_enforces_minimum_major_and_non_negative_minor(int major, int minor, string expected)
    {
        var actual = MacWebViewUserAgent.Format(major, minor);

        Assert.Equal(expected, actual);
        Assert.Matches(TokenPattern, actual);
    }

    [Fact]
    public void ConfigureEnvironment_always_sets_mac_safari_user_agent_and_non_persistent_store()
    {
        var apple = (AppleWKWebViewEnvironmentRequestedEventArgs)RuntimeHelpers.GetUninitializedObject(
            typeof(AppleWKWebViewEnvironmentRequestedEventArgs));

        SystemWebPage.ConfigureEnvironment(apple);

        Assert.True(apple.NonPersistentDataStore);
        Assert.Equal(MacWebViewUserAgent.Default, apple.ApplicationNameForUserAgent);
        Assert.Matches(TokenPattern, apple.ApplicationNameForUserAgent);

        apple.ApplicationNameForUserAgent = string.Empty;
        SystemWebPage.ConfigureEnvironment(apple);

        Assert.Equal(MacWebViewUserAgent.Default, apple.ApplicationNameForUserAgent);
    }
}
