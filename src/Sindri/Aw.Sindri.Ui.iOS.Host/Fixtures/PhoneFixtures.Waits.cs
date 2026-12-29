using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.iOS.Host.Fixtures;

/// <summary>The lines that say what a tap or a paste came to, each in a state that lasts: what it waits for is never answered.</summary>
internal static partial class PhoneFixtures
{
    private const string Export = "Retry the order export when the bucket is slow. ";

    private static Dictionary<string, Func<object>> Waits() => new(StringComparer.Ordinal)
    {
        ["5b-install-steps-copied"] = StepsCopied,
        ["6a-card-reply-releasing"] = Releasing,
        ["6h-boards-card-moving"] = Moving,
        ["6i-card-reply-taking-back"] = static () => Picked(
            new Sample(Replies: PhoneCardFixtures.WaitingOthers, Slow: "/sindri/agents/wake/cancel"), "card_1", then: null),
        ["6t-card-reply-cut"] = static () => Make("6c-card"),
        ["7j-needs-you-sending"] = Sending,
        ["9x-start-cut-text"] = static () => Make("9-start"),
        ["10e-usage-stopped-home-waits"] = static () => Home(LinkState.Connected(7415), "Usage", sample: new Sample(Slow: "/sindri/home")),
        ["12n-session-cut-text"] = static () => Make("12-session-chat"),
    };

    /// <summary>What a page needs from its view once that shows: a button is tapped, or a full box gets one more letter, which it cuts and says so.</summary>
    /// <param name="name">The page's name.</param>
    /// <param name="view">The view that shows it.</param>
    internal static void Act(string name, Control view)
    {
        var tapped = name switch
        {
            "6a-card-reply-releasing" => "Yes, release",
            "6i-card-reply-taking-back" => "Take back",
            _ => null,
        };
        if (tapped is not null)
        {
            Tap(view, tapped);
            return;
        }

        var (box, most) = name switch
        {
            "6t-card-reply-cut" => ("Reply", 4000),
            "9x-start-cut-text" => ("PromptBox", 8000),
            "12n-session-cut-text" => ("Message", 4000),
            _ => (null, 0),
        };
        if (box is null)
        {
            return;
        }

        var full = view.GetVisualDescendants().OfType<TextBox>().Single(b => b.IsEffectivelyVisible && string.Equals(b.Name, box, StringComparison.Ordinal));
        full.Text = string.Concat(Enumerable.Repeat(Export, (most / Export.Length) + 1))[..most];
        full.CaretIndex = most;
        full.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = "y" });
    }

    // why: the line stands where the finger is, so the button has to be on the screen first, as it is for a finger
    private static void Tap(Control view, string says)
    {
        var button = view.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && string.Equals(b.Content as string, says, StringComparison.Ordinal));
        button.BringIntoView();
        view.UpdateLayout();
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        button.Command!.Execute(button.CommandParameter);
    }

    private static FailureViewModel StepsCopied()
    {
        var page = Failure(LinkFailure.SindriNotInstalled);
        page.Note = PhoneLabels.Copied;
        return page;
    }

    private static HomeViewModel Releasing() => Picked(
        new Sample(Replies: PhoneCardFixtures.Uncertain, Slow: "/sindri/boards/cards/card_1/reply/release"),
        "card_1",
        static talk => talk.AskRelease.Execute(parameter: null));

    private static HomeViewModel Moving()
    {
        var home = Picked(new Sample(Slow: "/sindri/board-cards/move"), "card_1", then: null);
        if (((BoardsViewModel)home.Pages[0].Model).Panes.Beside is [PhoneBoardCard { Moves: [var to, ..] }])
        {
            to.Open.Execute(parameter: null);
        }

        return home;
    }

    private static HomeViewModel Sending()
    {
        var home = Home(LinkState.Connected(7415), "Needs You", sample: new Sample(Slow: "/sindri/decisions/DEC-1"));
        foreach (var needsYou in home.Pages.Select(static p => p.Model).OfType<NeedsYouViewModel>())
        {
            // why: the sample's question is a risky one, so the phone's owner is asked, who says yes, and the list may have just moved
            needsYou.Cards[0].Choices.Single(static c => c.IsYes).Send.Execute(parameter: null);
        }

        return home;
    }
}
