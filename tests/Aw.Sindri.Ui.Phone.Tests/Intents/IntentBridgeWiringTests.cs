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
        Assert.Equal([PhoneRig.Work.Id.Value, PhoneRig.Studio.Id.Value], result.Items!.Select(static item => item.Id));
        Assert.Equal(PhoneRig.Work.Id.Value, (await dispatcher.DispatchAsync(new IntentRequest("StartAgent"), ct)).ComputerId);
        book.NoteConnected(PhoneRig.Studio.Id, KnownInstants.Epoch.AddMinutes(2));
        Assert.Equal(PhoneRig.Studio.Id.Value, (await dispatcher.DispatchAsync(new IntentRequest("StartAgent"), ct)).ComputerId);
        Assert.Empty(rig.Sindri.Calls);
    }
}
