using System.Net;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>One saved computer whose Sindri takes notification addresses, and the steps the notification tests share.</summary>
internal sealed class NoticesRig
{
    internal const string Set = "PUT /app/push";
    internal const string Clear = "DELETE /app/push";

    internal NoticesRig()
    {
        Phone.Sindri.On(Set, string.Empty, HttpStatusCode.NoContent);
        Phone.Sindri.On(Clear, string.Empty, HttpStatusCode.NoContent);
    }

    internal PhoneRig Phone { get; } = new(new SavedComputer(PhoneRig.Studio, HasKey: true));

    internal SavedComputer Saved => Phone.Store.Data.Computers[0];

    internal IEnumerable<string> Calls() => Phone.Sindri.Calls.Where(static c => string.Equals(c, Set, StringComparison.Ordinal) || string.Equals(c, Clear, StringComparison.Ordinal));

    internal async Task<NoticesViewModel> Open()
    {
        await Phone.On<ComputersViewModel>().OpenNotices.Run();
        return Phone.On<NoticesViewModel>();
    }

    internal async Task Connect()
    {
        await Phone.Known(PhoneRig.Studio);
        await Visit();
    }

    // Connects and goes back to the list; the link stays up.
    internal async Task Visit()
    {
        await Phone.Tap();
        var home = await Phone.Until<HomeViewModel>();
        await Phone.Until(() => Phone.LinkPhaseOf(0) == LinkPhase.Connected && home.IsLive);
        await Phone.App.Notices.Settled;
        await home.OpenComputers.Run();
    }

    internal Task Disconnect() => Phone.App.Session.Disconnect(PhoneRig.Studio.Id);

    // The computer is told when the link says it is connected, which can be after the screen shows it.
    internal async Task Told(int calls)
    {
        await Phone.Until(() => Calls().Take(calls).Count() >= calls);
        await Phone.App.Notices.Settled;
    }

    // Taps the one computer's switch and waits for what that sends.
    internal async Task Flip(NoticesViewModel page)
    {
        await Assert.Single(page.Rows).Toggle.Run();
        await Phone.App.Notices.Settled;
    }

    internal async Task<NoticesViewModel> TurnOnWhileConnected()
    {
        await Connect();
        var page = await Open();
        await Flip(page);
        return page;
    }
}
