using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Avalonia.Platform;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Desktop;

namespace Aw.Sindri.Ui.Tests.Workshop;

/// <summary>Unit tests for <see cref="MacWebViewUserAgent"/> and in-memory <see cref="SystemWebPage"/> environment setup (issue 7463).</summary>
[Lane(TestLane.Unit)]
public sealed partial class MacWebViewUserAgentTests
{
    private const string SampleSafariPlistWithNestedDecoy =
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" +
        "<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n" +
        "<plist version=\"1.0\">\n" +
        "<dict>\n" +
        "    <key>ASWebAuthenticationSessionWebBrowserSupportCapabilities</key>\n" +
        "    <dict>\n" +
        "        <key>CFBundleShortVersionString</key>\n" +
        "        <string>99.9</string>\n" +
        "        <key>IsSupported</key>\n" +
        "        <true/>\n" +
        "    </dict>\n" +
        "    <key>CFBundleDocumentTypes</key>\n" +
        "    <array>\n" +
        "        <dict>\n" +
        "            <key>CFBundleShortVersionString</key>\n" +
        "            <string>88.8</string>\n" +
        "        </dict>\n" +
        "    </array>\n" +
        "    <key>CFBundleShortVersionString</key>\n" +
        "    <string>27.3.1</string>\n" +
        "</dict>\n" +
        "</plist>\n";

    [GeneratedRegex(@"^Version/(?<major>\d+)\.(?<minor>\d+) Safari/605\.1\.15$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    internal static partial Regex TokenPattern { get; }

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
    [InlineData("27.3.1", "Version/27.3 Safari/605.1.15")]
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
    [InlineData(27, 3, "Version/27.3 Safari/605.1.15")]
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
    public void ReadShortVersionFromPlist_ignores_doctype_and_nested_dict_decoys()
    {
        var version = MacWebViewUserAgent.ReadShortVersionFromPlist(SampleSafariPlistWithNestedDecoy);

        Assert.Equal("27.3.1", version);
        Assert.Equal("Version/27.3 Safari/605.1.15", MacWebViewUserAgent.FromPlist(SampleSafariPlistWithNestedDecoy));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("bplist00\x01\x02\x03")]
    [InlineData("<plist><dict><key>CFBundleShortVersionString</key><string>27.3")]
    [InlineData("<plist version=\"1.0\"><dict><key>CFBundleName</key><string>Safari</string></dict></plist>")]
    [InlineData("<plist version=\"1.0\"><dict><key>Nested</key><dict><key>CFBundleShortVersionString</key><string>27.3.1</string></dict></dict></plist>")]
    [InlineData("<plist version=\"1.0\"><dict><key>CFBundleShortVersionString</key><integer>27</integer></dict></plist>")]
    [InlineData("<plist version=\"1.0\"><dict><key>CFBundleShortVersionString</key><dict><key>a</key><string>27.3</string></dict></dict></plist>")]
    [InlineData("<plist version=\"1.0\"><dict><key>CFBundleShortVersionString</key><string/></dict></plist>")]
    [InlineData("<plist version=\"1.0\"><dict><key>CFBundleShortVersionString</key></dict></plist>")]
    [InlineData("<plist version=\"1.0\"><array><string>27.3.1</string></array></plist>")]
    public void ReadShortVersionFromPlist_and_FromPlist_handle_missing_malformed_binary_and_non_string_inputs(string? plistXml)
    {
        Assert.Null(MacWebViewUserAgent.ReadShortVersionFromPlist(plistXml));
        Assert.Equal(MacWebViewUserAgent.Default, MacWebViewUserAgent.FromPlist(plistXml));
    }

    [Fact]
    public void Resolve_uses_valid_plist_and_falls_back_on_null_or_read_exceptions()
    {
        Assert.Equal(
            "Version/27.3 Safari/605.1.15",
            MacWebViewUserAgent.Resolve(static () => SampleSafariPlistWithNestedDecoy));

        Assert.Equal(
            MacWebViewUserAgent.Default,
            MacWebViewUserAgent.Resolve(static () => null));

        Assert.Equal(
            MacWebViewUserAgent.Default,
            MacWebViewUserAgent.Resolve(static () => throw new IOException("disk error")));

        Assert.Equal(
            MacWebViewUserAgent.Default,
            MacWebViewUserAgent.Resolve(static () => throw new UnauthorizedAccessException("denied")));
    }

    [Fact]
    public void ConfigureEnvironment_sets_injected_mac_user_agent_and_non_persistent_store()
    {
        var apple = (AppleWKWebViewEnvironmentRequestedEventArgs)RuntimeHelpers.GetUninitializedObject(
            typeof(AppleWKWebViewEnvironmentRequestedEventArgs));

        SystemWebPage.ConfigureEnvironment(apple, "Version/18.3 Safari/605.1.15");

        Assert.True(apple.NonPersistentDataStore);
        Assert.Equal("Version/18.3 Safari/605.1.15", apple.ApplicationNameForUserAgent);

        apple.ApplicationNameForUserAgent = string.Empty;
        SystemWebPage.ConfigureEnvironment(apple, "Version/27.3 Safari/605.1.15");

        Assert.True(apple.NonPersistentDataStore);
        Assert.Equal("Version/27.3 Safari/605.1.15", apple.ApplicationNameForUserAgent);
    }

    [Fact]
    public void ConfigureEnvironment_sets_gtk_offscreen_and_ephemeral_data_manager()
    {
        var gtk = (GtkWebViewEnvironmentRequestedEventArgs)RuntimeHelpers.GetUninitializedObject(
            typeof(GtkWebViewEnvironmentRequestedEventArgs));

        SystemWebPage.ConfigureEnvironment(gtk, "Version/18.3 Safari/605.1.15");

        Assert.True(gtk.ExperimentalOffscreen);
        Assert.True(gtk.EphemeralDataManager);
        Assert.Null(gtk.ApplicationNameForUserAgent);
    }

    [Fact]
    public void ConfigureEnvironment_leaves_other_environment_args_untouched()
    {
        var other = (WindowsWebView2EnvironmentRequestedEventArgs)RuntimeHelpers.GetUninitializedObject(
            typeof(WindowsWebView2EnvironmentRequestedEventArgs));

        var exception = Record.Exception(() => SystemWebPage.ConfigureEnvironment(other, "Version/18.3 Safari/605.1.15"));

        Assert.Null(exception);
        Assert.False(other.ExperimentalOffscreen);
        Assert.False(other.IsInPrivateModeEnabled);
        Assert.False(other.EnableDevTools);
        Assert.Null(other.AdditionalBrowserArguments);
    }
}
