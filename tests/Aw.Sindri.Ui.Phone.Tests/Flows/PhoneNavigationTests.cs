using System.Net;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

[Lane(TestLane.Unit)]
public sealed class PhoneNavigationTests
{
    private static readonly Guid _nonce = Guid.AllBitsSet;

    [Fact]
    public void A_locked_tap_waits_for_unlock_and_only_opens_on_the_named_computer() => UiPump.Run(async () =>
    {
        var rig = new PhoneRig(new SavedComputer(PhoneRig.Studio, HasKey: true), new SavedComputer(PhoneRig.Work, HasKey: true));
        await rig.Paired(PhoneRig.Work);
        await rig.App.Navigate(Target(rig));
        Assert.Null(rig.App.Session.Current);
        await rig.On<LockViewModel>().Unlock.Run();
        var home = await rig.Until<HomeViewModel>();
        Assert.Equal(PhoneRig.Work.Id, home.Computer.Id);
        Assert.Equal(LinkPhase.Connected, rig.App.Session.State.Phase);
        Assert.Equal("Reviews", home.Tab);
        home.Tab = "Boards";
        await rig.App.Navigate(Target(rig));
        Assert.Equal("Boards", home.Tab);
    });

    [Fact]
    public void A_tap_for_another_computer_never_changes_the_current_computers_tab()
    {
        var rig = new PhoneRig(new SavedComputer(PhoneRig.Studio, HasKey: true), new SavedComputer(PhoneRig.Work, HasKey: true));
        rig.Run(async () =>
        {
            await rig.Paired(PhoneRig.Studio);
            await rig.Paired(PhoneRig.Work);
            await rig.Tap();
            var first = await rig.Until<HomeViewModel>();
            await rig.App.Navigate(Target(rig));
            var next = await rig.Until<HomeViewModel>();
            Assert.Equal("Boards", first.Tab);
            Assert.Equal(PhoneRig.Work.Id, next.Computer.Id);
            Assert.Equal("Reviews", next.Tab);
        });
    }

    [Fact]
    public void Expiry_is_checked_again_after_unlock() => UiPump.Run(async () =>
    {
        var rig = new PhoneRig(new SavedComputer(PhoneRig.Work, HasKey: true));
        await rig.App.Navigate(Target(rig));
        rig.Clock.Advance(PendingNavigation.Lifetime);
        await rig.On<LockViewModel>().Unlock.Run();
        Assert.Null(rig.App.Session.Current);
        Assert.Contains("expired", rig.App.NavigationNotice, StringComparison.Ordinal);
    });

    [Fact]
    public void Missing_computer_keeps_the_current_page_and_shows_a_notice()
    {
        var rig = new PhoneRig(new SavedComputer(PhoneRig.Studio, HasKey: true));
        rig.Run(async () =>
        {
            await rig.Paired(PhoneRig.Studio);
            await rig.Tap();
            var home = await rig.Until<HomeViewModel>();
            await rig.App.Navigate(Target(rig));
            Assert.Same(home, rig.App.Screen);
            Assert.NotNull(home.NavigationNotice);
            Assert.Equal("Boards", home.Tab);
        });
    }

    [Theory]
    [InlineData("mate?prompt=hello")]
    [InlineData("start-agent")]
    [InlineData("reviews?agent=codex")]
    [InlineData("sindri://mate")]
    [InlineData("0")]
    public void External_parameters_are_rejected(string text) =>
        Assert.Null(PendingNavigation.Parse("work", text, KnownInstants.Epoch, _nonce));

    [Fact]
    public async Task The_gate_returns_only_the_target_shown_before_unlock()
    {
        var owner = new FakeAppLock { Name = "Touch ID", Waits = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var gate = new BiometricGate(owner);
        Assert.Contains(owner.Name, gate.Label, StringComparison.Ordinal);
        owner.Name = IAppLock.Passcode;
        var target = new WriteTarget("card-1", "abc123", "Merge");
        var answer = gate.Confirm(target, TestContext.Current.CancellationToken);
        target = target with { ShortSha = "def456" };
        owner.Waits.SetResult(true);
        Assert.Equal("abc123", (await answer)?.ShortSha);
        Assert.Contains(owner.Name, Assert.Single(owner.Reasons), StringComparison.Ordinal);
        Assert.Contains("abc123", owner.Reasons[0], StringComparison.Ordinal);
        Assert.Equal(UnlockMethod.Biometrics, Assert.Single(owner.Asked));
        owner.IsAvailable = false;
        Assert.Null(await gate.Confirm(target, TestContext.Current.CancellationToken));
        Assert.Contains("passcode", gate.Guidance, StringComparison.Ordinal);
        _ = Assert.Single(owner.Asked);
    }

    [Fact]
    public void Only_unsupported_routes_suggest_updating_the_computer()
    {
        const string expected = "Update Sindri on Studio to use Reviews.";
        Assert.Equal(expected, RemoteFeatureMismatch.Message(HttpStatusCode.NotFound, code: null, computer: "Studio", feature: "Reviews"));
        Assert.Equal(expected, RemoteFeatureMismatch.Message(status: null, code: "SND-AUTH-002", computer: "Studio", feature: "Reviews"));
        Assert.Null(RemoteFeatureMismatch.Message(HttpStatusCode.Conflict, code: null, computer: "Studio", feature: "Reviews"));
    }

    private static PendingNavigation Target(PhoneRig rig) =>
        new(PhoneRig.Work.Id, PhoneTabId.Reviews, rig.Clock.GetUtcNow() + PendingNavigation.Lifetime, _nonce);
}
