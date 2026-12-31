using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Phone.Intents;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Intents;

[Trait("Lane", "unit")]
public sealed class IntentBridgeWiringTests
{
    [Fact]
    public async Task Computer_query_and_default_follow_the_live_book_without_dialling()
    {
        var studio = new SavedComputer(PhoneRig.Studio, HasKey: true, LastConnected: KnownInstants.Epoch);
        var work = new SavedComputer(PhoneRig.Work, HasKey: true, LastConnected: KnownInstants.Epoch.AddMinutes(1));
        var rig = new PhoneRig(studio, work);
        var book = new PhoneBook(rig.Store);
        using var runner = new PhoneIntentRunner(rig.Ports(), book);
        var dispatcher = new PhoneIntentDispatcher(runner, book, new BoardCache(), new IntentSpokenFormatter(), rig.Clock);
        var ct = TestContext.Current.CancellationToken;

        var payload = Encoding.UTF8.GetBytes("""{"intent":"ListComputers"}""");
        var result = IntentBridgeMarshaling.DecodeResponse(await dispatcher.DispatchUtf8Async(payload, ct)).Value;
        Assert.True(result.Ok);
        Assert.Equal([PhoneRig.Work.Id.Value, PhoneRig.Studio.Id.Value], result.Items!.Select(static item => item.Id), StringComparer.Ordinal);
        Assert.Equal(PhoneRig.Work.Id.Value, (await dispatcher.DispatchAsync(new IntentRequest("StartAgent"), ct)).ComputerId);
        book.NoteConnected(PhoneRig.Studio.Id, KnownInstants.Epoch.AddMinutes(2));
        Assert.Equal(PhoneRig.Studio.Id.Value, (await dispatcher.DispatchAsync(new IntentRequest("StartAgent"), ct)).ComputerId);
        Assert.Empty(rig.Sindri.Calls);
    }

    [Fact]
    public void Cold_start_waits_for_the_scene_and_owner_before_connecting() => UiPump.Run(async () =>
    {
        var rig = new PhoneRig(new SavedComputer(PhoneRig.Studio, HasKey: true));
        rig.Lock.Passes = false;
        using var host = new PhoneIntentHost(rig.Ports());
        host.Book.SetLock(on: false, TimeSpan.Zero);
        var response = await host.DispatchAsync("""{"intent":"StartAgent"}"""u8.ToArray(), static run => run());
        Assert.True(IntentBridgeMarshaling.DecodeResponse(response).Value.RequiresForeground);
        Assert.Empty(rig.Lock.Asked);
        var phone = new PhoneViewModel(host.Ports, rig.Tabs, host.Book);
        host.Attach(phone);
        Assert.Equal([UnlockMethod.Biometrics], rig.Lock.Asked);
        _ = Assert.IsType<ComputersViewModel>(phone.Screen);
        Assert.Empty(rig.Sindri.Calls);
    });

    [Fact]
    public void Warm_link_lists_boards_on_the_selected_computer_and_keeps_real_titles() => UiPump.Run(async () =>
    {
        var rig = new PhoneRig(new SavedComputer(PhoneRig.Studio, HasKey: true));
        await rig.Paired(PhoneRig.Studio);
        using var host = new PhoneIntentHost(rig.Ports());
        var phone = new PhoneViewModel(host.Ports, rig.Tabs, host.Book);
        host.Attach(phone);
        phone.Session.Pick(PhoneRig.Studio);
        await phone.Session.Connect();
        rig.Sindri.On("GET /sindri/boards", """{"boards":[{"id":"brd_launch","name":"Launch notes","columns":["Todo"]}]}""");
        var payload = """{"intent":"ListBoards","computerId":"studio"}"""u8.ToArray();
        var result = IntentBridgeMarshaling.DecodeResponse(await host.DispatchAsync(payload, static run => run())).Value;
        Assert.True(result.Ok);
        Assert.Equal("studio", result.ComputerId);
        Assert.Equal("Launch notes", Assert.Single(result.Items!).Title);
        Assert.Equal(0, phone.Session.ActiveLeaseCount(PhoneRig.Studio.Id));
        await phone.Session.StopAll();
    });

    [Fact]
    public async Task Every_shortcut_copies_its_own_phrase()
    {
        var rig = new PhoneRig();
        var guide = new SiriShortcutsViewModel(rig.Clipboard, static () => { });
        Assert.Equal(6, guide.Phrases.Count);
        foreach (var row in guide.Phrases)
        {
            await row.Copy.Run();
            Assert.Equal(row.Text, rig.Clipboard.Text);
        }
    }
}
