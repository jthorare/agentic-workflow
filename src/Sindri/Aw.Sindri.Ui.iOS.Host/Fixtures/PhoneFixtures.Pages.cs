using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.iOS.Host.Fixtures;

/// <summary>The sample pages for notifications, for removing a computer and for a link that failed.</summary>
internal static partial class PhoneFixtures
{
    private static NoticesViewModel Notices(bool refused)
    {
        var page = new NoticesViewModel(Wait, Skip, Skip);
        NoticeRow[] rows =
        [
            new(ComputerId.Create("studio-mac").Value, "studio-mac", "Tells this phone when a question waits", isOn: true, Nothing()),
            new(ComputerId.Create("work-laptop").Value, "work laptop", "Turned on at the next connect", isOn: true, Nothing()),
            new(ComputerId.Create("devbox").Value, "devbox", "Has no Apple key yet. See its Sindri settings.", isOn: true, Nothing()),
            new(ComputerId.Create("build-box").Value, "build-box", "Its Sindri is too old for notifications. Update Sindri on it.", isOn: false, Nothing()),
        ];
        page.Show(refused, rows, canTryAgain: true);
        return page;
    }

    private static RemoveComputerViewModel Remove(string? problem, bool elsewhere = false)
    {
        var told = problem is null || elsewhere ? problem : PhoneLabels.KeyNotConfirmed(_studio, problem);
        var view = new RemoveComputerViewModel(_studio, hasKey: true, _ => Task.FromResult(told), static () => Task.FromResult<string?>(null), Wait);
        if (told is not null)
        {
            view.Remove.Execute(parameter: null);
        }

        return view;
    }

    private static ComputerFormViewModel Tapped(ComputerFormViewModel page)
    {
        page.TapLine = PhoneLabels.TapOverPage(_studio);
        return page;
    }

    private static RemoveComputerViewModel Tapped(RemoveComputerViewModel page)
    {
        page.TapLine = PhoneLabels.TapOverPage(_studio);
        return page;
    }

    private static FailureViewModel Told(FailureCard card) => new("studio-mac", card, static _ => Task.CompletedTask, Skip);

    private static FailureViewModel Failure(LinkFailure failure, bool asksForLocalNetwork = false, PasswordTrace sent = PasswordTrace.None) =>
        new("studio-mac", FailureText.For(failure, _studio, detail: null, asksForLocalNetwork, sent), static _ => Task.CompletedTask, Skip);

    // the line over the list when a tapped notification could not lead anywhere
    private static ComputersViewModel TapNoted(ComputersViewModel list)
    {
        list.TapLine = PhoneLabels.TapNotReached(_studio);
        return list;
    }

    // the line under the cards that stay when a later read of Needs You failed
    private static HomeViewModel NotReadAgain(HomeViewModel home)
    {
        foreach (var page in home.Pages)
        {
            if (page.Model is NeedsYouViewModel needsYou)
            {
                needsYou.Problem = "Sindri didn't answer. Check that it runs on your computer.";
            }
        }

        return home;
    }
}
