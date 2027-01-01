using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Desktop;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Desktop;

/// <summary>Live macOS CoreVideo and IOKit bindings and shipped startup entry points for <see cref="MacDisplayWake"/>; skipped off macOS.</summary>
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

    [Fact]
    public async Task Shipped_StartDesktop_and_EnsureActiveDisplay_succeed_on_live_macOS()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "macOS only");
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        var code = MacDisplayWake.ProbeDisplayLink();
        Assert.SkipWhen(code != MacDisplayWake.CvReturnSuccess, string.Create(CultureInfo.InvariantCulture, $"no active macOS display in this session (CVReturn {code})"));

        using var direct = MacDisplayWake.EnsureActiveDisplay(TimeProvider.System);
        Assert.Null(direct);

        var channel = new FakeInstanceChannel();
        var holder = new FakeSingleInstance(channel);
        Assert.True(await holder.TryClaim(TestContext.Current.CancellationToken));
        await using var reader = new InstanceReader(holder, TestContext.Current.CancellationToken);
        using var errors = new StringWriter();
        var log = new RecordingLogger();

        var exit = Composition.StartDesktop(
            () => new SindriPlatform(
                new InMemoryEndpointRecords(),
                new InMemoryHumanToken(),
                new InMemoryPreferencesStore(),
                new FakeMotionPreference(),
                new FakeSingleInstance(channel),
                new FakeTray()),
            TimeProvider.System,
            [],
            errors,
            log);

        Assert.Equal(0, exit);
        Assert.Equal(string.Empty, errors.ToString());
        Assert.Empty(log.Entries);
        Assert.Equal([InstanceMessages.Focus], await reader.Take(1));
    }
}
