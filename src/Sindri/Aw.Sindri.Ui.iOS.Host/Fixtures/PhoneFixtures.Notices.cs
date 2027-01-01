using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.iOS.Host.Fixtures;

/// <content>The Notifications page.</content>
internal static partial class PhoneFixtures
{
    // The screens whose fixtures are in files of their own.
    private static IEnumerable<KeyValuePair<string, Func<object>>> Others() => StartFixtures
        .Screens(Over, PhoneCardFixtures.Screens(
            Opened, MateFixtures.Screens(static sample => Home(LinkState.Connected(7415), "Mate", new Sample(Mate: sample)))))
        .Concat(SessionFixtures.Screens(Over))
        .Concat(States())
        .Concat(NoticeStates());

    private static Dictionary<string, Func<object>> NoticeStates() => new(StringComparer.Ordinal)
    {
        ["L4-notifications"] = static () => Notices(refused: false),
        ["L4b-notifications-refused"] = static () => Notices(refused: true),
        ["L4c-notifications-private"] = static () => Notices(refused: false, open: false),
        ["L4d-notifications-loading"] = static () => new NoticesViewModel(Wait, Skip, Skip) { IsLoading = true },
    };

    private static NoticesViewModel Notices(bool refused, bool open = true)
    {
        var page = new NoticesViewModel(Wait, Skip, Skip);
        NoticeRow[] rows =
        [
            new(ComputerId.Create("studio-mac").Value, "studio-mac", "Sends notifications to this phone", isOn: true, Nothing()),
            new(ComputerId.Create("work-laptop").Value, "work laptop", "Turned on at the next connect", isOn: true, Nothing()),
            new(ComputerId.Create("devbox").Value, "devbox", "Has no Apple key yet. Run 'sindri doctor' on it for the steps.", isOn: true, Nothing()),
            new(ComputerId.Create("build-box").Value, "build-box", "Its Sindri is too old for notifications. Update Sindri on it.", isOn: false, Nothing()),
        ];
        page.ShowsWhenLocked = open && !refused;
        page.Choices.Show(PhoneData.New);
        page.Show(refused, rows, canTryAgain: true);
        return page;
    }
}
