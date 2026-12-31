using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Desktop;

namespace Aw.Sindri.Ui.Tests.Desktop;

/// <summary>Live macOS CoreVideo and IOKit bindings for <see cref="MacDisplayWake"/>; skipped off macOS.</summary>
[Lane(TestLane.Integration)]
public sealed class MacDisplayWakeNativeTests
{
    private const int CvReturnLast = -6699;
    private const int CvReturnFirst = -6660;

    [Fact]
    public void MacOS_display_link_probe_and_user_activity_assertion_bind_cleanly()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "macOS only");
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        var code = MacDisplayWake.ProbeDisplayLink();
        Assert.True(code is MacDisplayWake.CvReturnSuccess or (>= CvReturnLast and <= CvReturnFirst), string.Create(CultureInfo.InvariantCulture, $"Unexpected CVReturn code: {code}"));

        using var assertion = MacDisplayWake.DeclareUserActivity();
        Assert.NotNull(assertion);
    }
}
