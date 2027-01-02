using System.Globalization;
using System.Text;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Intents;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Widgets;

namespace Aw.Sindri.Ui.Phone.Tests.Widgets;

/// <summary>A widget's button and a silent notification, from what iOS hands over to the page or the file it ends in.</summary>
[Trait("Lane", "unit")]
public sealed class WidgetHostTests : IDisposable
{
    private const string Install = "0123456789abcdef0123456789abcdef";
#pragma warning disable MA0136 // why: the raw string is JSON, where a line end changes nothing
    private const string Reviews = """
        {"login":"joi","loginPrompt":null,"notice":null,"freshness":[],"stale":null,"library":{"state":"ready","docs":1,"withErrors":0,"unreadableRoots":0,"text":""},"waitingCount":1,
        "groups":[{"kind":"waiting","title":"Waiting on you","sections":[{"by":"repo","id":null,"name":"demo/app","rows":[{"repo":"demo/app","number":42,"title":"Fix cache race","author":"alex",
        "draft":false,"openedAt":"2026-01-01T00:00:00Z","lastActivity":"2026-01-01T00:00:00Z","waiting":"requested","waitingText":"review requested","newCommits":null,"ci":"pass",
        "requiredOpen":null,"requiredText":null,"claimsDoc":false,"href":"/reviews/demo/app/42"}]}]}],"empty":null,"connect":null}
        """;
#pragma warning restore MA0136

    private readonly PhoneRig _rig = new(new SavedComputer(PhoneRig.Studio, HasKey: true));
    private readonly InMemoryWidgetSnapshotStorage _file = new();
    private readonly PhoneIntentHost _host;

    public WidgetHostTests()
    {
        _host = new PhoneIntentHost(_rig.Ports(), new WidgetPorts(_file, static () => { }));
        Waits.Decisions(_rig.Sindri, risky: true, "DEC-1", "DEC-2");
        _rig.Sindri.On("GET /sindri/reviews", Reviews);
        _rig.Sindri.On("GET /sindri/boards", """{"boards":[{"id":"brd_1","name":"Launch notes","columns":["Todo"]}]}""");
    }

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task A_silent_notification_reads_the_computer_and_changes_nothing_there()
    {
        await _rig.Paired(PhoneRig.Studio);

        Assert.Equal(WidgetPushResult.NewData, await _host.Pushed(unlocked: true, Install, static _ => Task.FromResult<ComputerId?>(PhoneRig.Studio.Id)));

        var studio = (await Shown())!.Computers.Single();
        Assert.Equal((2, 1, 1, true), (studio.NeedsYouCount, studio.ReviewsWaitingCount, studio.ActiveBoardsCount, studio.IsOnline));
        Assert.Equal(("Title of DEC-1", true), (studio.NeedsYou[0].Title, studio.NeedsYou[0].HighRisk));
        Assert.Equal("demo/app#42", studio.Reviews.Single().Id);
        Assert.Equal("Launch notes", studio.Boards.Single().Title);
        Assert.All(_rig.Sindri.Calls, static call => Assert.StartsWith("GET ", call, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_silent_notification_on_a_locked_phone_reads_no_key_and_calls_nobody()
    {
        static Task<ComputerId?> Keychain(InstallId install) => throw new InvalidOperationException($"the keychain was asked for {install}");

        Assert.Equal(WidgetPushResult.NoData, await _host.Pushed(unlocked: false, Install, Keychain));
        Assert.Equal(WidgetPushResult.NoData, await _host.Pushed(unlocked: true, "no install", Keychain));
        Assert.Equal(WidgetPushResult.NoData, await _host.Pushed(unlocked: true, Install, static _ => Task.FromResult<ComputerId?>(null)));

        Assert.Empty(_rig.Sindri.Calls);
        Assert.Empty(_rig.Transport.SignIns);
    }

    [Fact]
    public async Task A_computer_that_answers_too_late_ends_within_the_time_iOS_gives()
    {
        await _rig.Paired(PhoneRig.Studio);
        _ = _rig.Sindri.Hold(Waits.Rows);
        var pushed = _host.Pushed(unlocked: true, Install, static _ => Task.FromResult<ComputerId?>(PhoneRig.Studio.Id));
        await _rig.Until(() => _rig.Sindri.Calls.Contains(Waits.Rows, StringComparer.Ordinal));

        _rig.Clock.Advance(WidgetSnapshotBuilder.Within);

        Assert.Equal(WidgetPushResult.Failed, await pushed.WaitAsync(TimeSpan.FromSeconds(20), TimeProvider.System, TestContext.Current.CancellationToken));
        Assert.False((await Shown())!.Computers.Single().IsOnline);
    }

    [Theory]
    [InlineData("needs-you", "NeedsYou")]
    [InlineData("mate", "Mate")]
    [InlineData("reviews", "Reviews")]
    [InlineData("boards", "Boards")]
    public void A_button_opens_its_page_only_after_the_owner_unlocked(string door, string tab) => UiPump.Run(async () =>
    {
        await _rig.Paired(PhoneRig.Studio);
        var paired = _rig.Transport.SignIns.Count;
        await _host.OpenDoor(Door(door));   // the app has no screen yet
        var phone = new PhoneViewModel(_host.Ports, _rig.Tabs, _host.Book);
        _host.Attach(phone);
        var locked = Assert.IsType<LockViewModel>(phone.Screen);
        Assert.Equal(paired, _rig.Transport.SignIns.Count);

        await locked.Unlock.Run();
        await _rig.Until(() => phone.Screen is HomeViewModel { IsLive: true } home && home.Pages.Single(static p => p.IsShown).Id == Enum.Parse<PhoneTabId>(tab));

        await phone.Session.StopAll();
    });

    [Theory]
    [InlineData("settings", "studio", 4)]
    [InlineData("needs-you", "unknown", 4)]
    [InlineData("needs-you", "studio", -1)]
    [InlineData("needs-you", "studio", 60)]
    public void A_door_that_is_unknown_or_too_old_or_lasts_too_long_dials_nobody(string door, string computer, int minutes) => UiPump.Run(async () =>
    {
        _host.Book.SetLock(on: false, TimeSpan.Zero);
        var phone = new PhoneViewModel(_host.Ports, _rig.Tabs, _host.Book);
        _host.Attach(phone);

        await _host.OpenDoor(Door(door, computer, minutes));
        await _host.OpenDoor("not json"u8.ToArray());

        _ = Assert.IsType<ComputersViewModel>(phone.Screen);
        Assert.Empty(_rig.Transport.SignIns);
    });

    [Fact]
    public async Task Refresh_reads_every_computer_without_opening_a_page()
    {
        await _rig.Paired(PhoneRig.Studio);

        await _host.OpenDoor(Door("refresh", WidgetSnapshot.AllComputersId));

        Assert.Equal(2, (await Shown())!.AllComputers.NeedsYouCount);
    }

    [Fact]
    public void All_computers_opens_the_one_used_last() => UiPump.Run(async () =>
    {
        await _rig.Paired(PhoneRig.Studio);
        _host.Book.SetLock(on: false, TimeSpan.Zero);
        var phone = new PhoneViewModel(_host.Ports, _rig.Tabs, _host.Book);
        _host.Attach(phone);

        await _host.OpenDoor(Door("mate", WidgetSnapshot.AllComputersId));

        await _rig.Until(() => phone.Screen is HomeViewModel { IsLive: true } home && string.Equals(home.Tab, "Mate", StringComparison.Ordinal));
        await phone.Session.StopAll();
    });

    // The shape WidgetDoorIntents.swift writes: an upper-case UUID, and a date without parts of a second.
    private static byte[] Door(string door, string computer = "studio", int minutes = 4)
    {
        var until = KnownInstants.Epoch.AddMinutes(minutes).UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        return Encoding.UTF8.GetBytes(
            $$"""{"computerId":"{{computer}}","door":"{{door}}","expiresAt":"{{until}}","nonce":"5B2C7C5E-6B0B-4B3E-9D0B-0C0F4B0E7A11"}""");
    }

    private async Task<WidgetSnapshot?> Shown()
    {
        using var store = new WidgetSnapshotStore(_file);
        return (await store.ReadAsync(TestContext.Current.CancellationToken)).Value;
    }
}
