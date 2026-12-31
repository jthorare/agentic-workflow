using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Desktop;
using Aw.Sindri.Ui.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Desktop;

/// <summary>Regression tests for issue #7465: waking a sleeping macOS display before Avalonia.Native creates its CVDisplayLink.</summary>
[Lane(TestLane.Unit)]
public sealed class MacDisplayWakeTests
{
    private const int CvReturnInvalidArgument = -6661;

    [Fact]
    public void Awake_display_returns_null_without_declaring_user_activity_or_waiting()
    {
        var clock = new FakeTimeProvider(A.Noon);
        var wakeCalls = 0;
        var waitCalls = 0;

        using var assertion = MacDisplayWake.EnsureActiveDisplay(
            static () => MacDisplayWake.CvReturnSuccess,
            () =>
            {
                wakeCalls++;
                return new TrackingAssertion();
            },
            clock,
            _ => waitCalls++,
            MacDisplayWake.DefaultTimeout);

        Assert.Null(assertion);
        Assert.Equal(0, wakeCalls);
        Assert.Equal(0, waitCalls);
    }

    [Fact]
    public void Sleeping_display_declares_user_activity_polls_until_active_and_keeps_assertion_open()
    {
        var clock = new FakeTimeProvider(A.Noon);
        var probes = 0;
        var waits = new List<TimeSpan>();
        var created = new TrackingAssertion();

        using var assertion = MacDisplayWake.EnsureActiveDisplay(
            () => ++probes < 4 ? CvReturnInvalidArgument : MacDisplayWake.CvReturnSuccess,
            () => created,
            clock,
            delay =>
            {
                waits.Add(delay);
                clock.Advance(delay);
            },
            TimeSpan.FromSeconds(1));

        Assert.Same(created, assertion);
        Assert.Equal(0, created.Disposals);
        Assert.Equal(4, probes);
        Assert.Equal([MacDisplayWake.PollInterval, MacDisplayWake.PollInterval], waits);
    }

    [Fact]
    public void Unavailable_display_releases_assertion_and_throws_after_timeout()
    {
        var clock = new FakeTimeProvider(A.Noon);
        var created = new TrackingAssertion();
        var waited = TimeSpan.Zero;

        var failure = Assert.Throws<InvalidOperationException>(() =>
            MacDisplayWake.EnsureActiveDisplay(
                static () => CvReturnInvalidArgument,
                () => created,
                clock,
                delay =>
                {
                    waited += delay;
                    clock.Advance(delay);
                },
                TimeSpan.FromMilliseconds(120)));

        Assert.Contains("-6661", failure.Message, StringComparison.Ordinal);
        Assert.Equal(TimeSpan.FromMilliseconds(120), waited);
        Assert.Equal(1, created.Disposals);
    }

    [Fact]
    public void Failed_wake_declaration_throws_without_waiting_out_the_timeout()
    {
        var clock = new FakeTimeProvider(A.Noon);
        var waitCalls = 0;

        var failure = Assert.Throws<InvalidOperationException>(() =>
            MacDisplayWake.EnsureActiveDisplay(
                static () => CvReturnInvalidArgument,
                static () => null,
                clock,
                _ => waitCalls++,
                MacDisplayWake.DefaultTimeout));

        Assert.Contains("-6661", failure.Message, StringComparison.Ordinal);
        Assert.Equal(0, waitCalls);
    }

    [Fact]
    public void StartDesktop_releases_wake_assertion_when_platform_setup_completes()
    {
        var assertion = new TrackingAssertion();
        var disposedBeforeSetup = true;
        var disposedAfterSetup = false;

        var exit = Composition.StartDesktop(
            () => assertion,
            onPlatformReady =>
            {
                Assert.NotNull(onPlatformReady);
                disposedBeforeSetup = assertion.IsDisposed;
                onPlatformReady();
                disposedAfterSetup = assertion.IsDisposed;
                return 0;
            });

        Assert.Equal(0, exit);
        Assert.False(disposedBeforeSetup);
        Assert.True(disposedAfterSetup);
        Assert.True(assertion.IsDisposed);
    }

    [Fact]
    public void StartDesktop_releases_wake_assertion_if_lifetime_throws_before_platform_setup()
    {
        var assertion = new TrackingAssertion();

        _ = Assert.Throws<InvalidOperationException>(() =>
            Composition.StartDesktop(
                () => assertion,
                _ => throw new InvalidOperationException("simulated early failure")));

        Assert.True(assertion.IsDisposed);
    }

    [Fact]
    public void StartDesktop_never_starts_Avalonia_and_exits_2_with_SND_UI_004_when_display_stays_unavailable()
    {
        var channel = new FakeInstanceChannel();
        var instance = new FakeSingleInstance(channel);
        using var errors = new StringWriter();
        var log = new RecordingLogger();
        var avaloniaStarted = false;
        var clock = new FakeTimeProvider(A.Noon);
        var assertion = new TrackingAssertion();

        var exit = SingleLaunch.Run(
            instance,
            [],
            () => Composition.StartDesktop(
                () => MacDisplayWake.EnsureActiveDisplay(
                    static () => CvReturnInvalidArgument,
                    () => assertion,
                    clock,
                    clock.Advance,
                    TimeSpan.FromMilliseconds(100)),
                _ =>
                {
                    avaloniaStarted = true;
                    return 0;
                }),
            errors,
            log);

        Assert.Equal(2, exit);
        Assert.False(avaloniaStarted);
        Assert.Equal(1, assertion.Disposals);
        Assert.Equal("sindri-ui: failed (SND-UI-004: InvalidOperationException)" + Environment.NewLine, errors.ToString());
        Assert.Equal("SND-UI-004", Assert.Single(log.Entries).EventName);
    }

    private sealed class TrackingAssertion : IDisposable
    {
        private int _disposals;

        public int Disposals => _disposals;

        public bool IsDisposed => _disposals > 0;

        public void Dispose() => Interlocked.Increment(ref _disposals);
    }
}
