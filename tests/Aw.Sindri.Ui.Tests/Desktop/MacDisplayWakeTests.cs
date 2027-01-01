using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Desktop;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Desktop;

/// <summary>Regression tests for issue #7465: waking a sleeping macOS display before claiming the single-instance lock or initializing Avalonia.</summary>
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
            _ => waitCalls++);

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
            });

        Assert.Same(created, assertion);
        Assert.Equal(0, created.Disposals);
        Assert.Equal(4, probes);
        Assert.Equal([MacDisplayWake.PollInterval, MacDisplayWake.PollInterval], waits);
    }

    [Fact]
    public void Default_timeout_waits_full_five_seconds_releases_assertion_and_throws()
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
                }));

        Assert.Contains("-6661", failure.Message, StringComparison.Ordinal);
        Assert.Equal(MacDisplayWake.DefaultTimeout, waited);
        Assert.Equal(TimeSpan.FromSeconds(5), waited);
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
                _ => waitCalls++));

        Assert.Contains("-6661", failure.Message, StringComparison.Ordinal);
        Assert.Equal(0, waitCalls);
    }

    [Fact]
    public void Compose_attaches_onPlatformReady_to_AfterPlatformServicesSetup()
    {
        var platform = TestPlatform(new FakeSingleInstance(new FakeInstanceChannel()));
        var assertion = new TrackingAssertion();
        var builder = Composition.Compose(platform, new FakeTimeProvider(A.Noon), [], assertion.Dispose);

        Assert.False(assertion.IsDisposed);
        builder.AfterPlatformServicesSetupCallback(builder);
        Assert.True(assertion.IsDisposed);
    }

    [Fact]
    public void RunWithDisplayWake_wakes_display_before_claiming_single_instance_lock_and_releases_after_setup()
    {
        var events = new List<string>();
        var channel = new FakeInstanceChannel();
        var instance = new ObservingSingleInstance(new FakeSingleInstance(channel), () => events.Add("claim"));
        var assertion = new TrackingAssertion();
        using var errors = new StringWriter();
        var log = new RecordingLogger();
        var disposedBeforeSetup = true;
        var disposedAfterSetup = false;

        var exit = Composition.RunWithDisplayWake(
            () =>
            {
                events.Add("wake");
                return assertion;
            },
            () => TestPlatform(instance),
            (compose, releaseWake) => SingleLaunch.Run(
                compose,
                [],
                platform =>
                {
                    var builder = Composition.Compose(platform, new FakeTimeProvider(A.Noon), [], releaseWake);
                    disposedBeforeSetup = assertion.IsDisposed;
                    builder.AfterPlatformServicesSetupCallback(builder);
                    disposedAfterSetup = assertion.IsDisposed;
                    return 0;
                },
                errors,
                log));

        Assert.Equal(0, exit);
        Assert.Equal(["wake", "claim"], events);
        Assert.False(disposedBeforeSetup);
        Assert.True(disposedAfterSetup);
    }

    [Fact]
    public async Task RunWithDisplayWake_releases_assertion_when_second_launch_hands_over()
    {
        var channel = new FakeInstanceChannel();
        var holder = new FakeSingleInstance(channel);
        Assert.True(await holder.TryClaim(TestContext.Current.CancellationToken));
        await using var reader = new InstanceReader(holder, TestContext.Current.CancellationToken);
        var assertion = new TrackingAssertion();
        using var errors = new StringWriter();
        var log = new RecordingLogger();
        var appStarted = false;

        var exit = Composition.RunWithDisplayWake(
            () => assertion,
            () => TestPlatform(new FakeSingleInstance(channel)),
            (compose, _) => SingleLaunch.Run(
                compose,
                [],
                _ =>
                {
                    appStarted = true;
                    return 0;
                },
                errors,
                log));

        Assert.Equal(0, exit);
        Assert.False(appStarted);
        Assert.True(assertion.IsDisposed);
        Assert.Equal([InstanceMessages.Focus], await reader.Take(1));
    }

    [Fact]
    public void RunWithDisplayWake_never_claims_lock_or_starts_Avalonia_and_exits_2_when_display_unavailable()
    {
        var channel = new FakeInstanceChannel();
        var claimed = false;
        var instance = new ObservingSingleInstance(new FakeSingleInstance(channel), () => claimed = true);
        using var errors = new StringWriter();
        var log = new RecordingLogger();
        var avaloniaStarted = false;
        var clock = new FakeTimeProvider(A.Noon);
        var assertion = new TrackingAssertion();

        var exit = Composition.RunWithDisplayWake(
            () => MacDisplayWake.EnsureActiveDisplay(
                static () => CvReturnInvalidArgument,
                () => assertion,
                clock,
                clock.Advance,
                TimeSpan.FromMilliseconds(100)),
            () => TestPlatform(instance),
            (compose, _) => SingleLaunch.Run(
                compose,
                [],
                _ =>
                {
                    avaloniaStarted = true;
                    return 0;
                },
                errors,
                log));

        Assert.Equal(2, exit);
        Assert.False(claimed);
        Assert.False(avaloniaStarted);
        Assert.Equal(1, assertion.Disposals);
        Assert.Equal("sindri-ui: failed (SND-UI-004: InvalidOperationException)" + Environment.NewLine, errors.ToString());
        Assert.Equal("SND-UI-004", Assert.Single(log.Entries).EventName);
    }

    private static SindriPlatform TestPlatform(ISingleInstance instance) =>
        new(new InMemoryEndpointRecords(), new InMemoryHumanToken(), new InMemoryPreferencesStore(), new FakeMotionPreference(), instance, new FakeTray());

    private sealed class TrackingAssertion : IDisposable
    {
        private int _disposals;

        public int Disposals => _disposals;

        public bool IsDisposed => _disposals > 0;

        public void Dispose() => Interlocked.Increment(ref _disposals);
    }

    private sealed class ObservingSingleInstance(ISingleInstance inner, Action onClaim) : ISingleInstance
    {
        public ValueTask<bool> TryClaim(CancellationToken cancellationToken)
        {
            onClaim();
            return inner.TryClaim(cancellationToken);
        }

        public ValueTask<bool> Send(string message, CancellationToken cancellationToken) => inner.Send(message, cancellationToken);

        public IAsyncEnumerable<InstanceMessage> Messages(CancellationToken cancellationToken) => inner.Messages(cancellationToken);

        public void Retire() => inner.Retire();

        public int? HolderProcessId() => inner.HolderProcessId();

        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }
}
