using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.iOS.Host.Fixtures;

/// <summary>The screens that are read at a glance: the computers and the usage.</summary>
internal static partial class PhoneFixtures
{
    private static Dictionary<string, Func<object>> Glances() => new(StringComparer.Ordinal)
    {
        ["1-computers"] = () => List(
            new ComputerRow("studio-mac", "dev@studio-mac.local", "connected", PhoneTone.Ok, Nothing()) { Waiting = "2" },
            new ComputerRow("devbox", "dev@192.168.1.20", "last connected yesterday", PhoneTone.Neutral, Nothing()),
            new ComputerRow("work laptop", "dev@work-mbp.local", "asleep or off", PhoneTone.Warning, Nothing())),
        ["1c-computers-none-connected"] = () => List(
            new ComputerRow("devbox", "dev@192.168.1.20", "last connected yesterday", PhoneTone.Neutral, Nothing())),
        ["1b-computers-empty"] = () => List(),
        ["2k-add-computer-key"] = static () =>
        {
            var form = Form(FormMode.Add, "studio-mac.local");
            form.PickKey.Execute(parameter: null);
            return form;
        },
        ["10-usage"] = () => Home(LinkState.Connected(7415), "Usage"),
        ["10d-usage-high"] = () => Home(LinkState.Connected(7415), "Usage", sample: new Sample(High: true)),
        ["10b-usage-unseen"] = () => Home(LinkState.Connected(7415), "Usage", sample: new Sample(Empty: true)),
        ["10c-usage-unread"] = () => Home(LinkState.Connected(7415), "Usage", sample: new Sample(Empty: true, Lanes: "unavailable")),
    };

    private static ComputersViewModel List(params ComputerRow[] rows)
    {
        var list = new ComputersViewModel(Skip, Skip, Skip, Skip, Wait);
        list.Show(rows, "After 5 minutes", setAside: null);
        return list;
    }
}
