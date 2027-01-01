using System.Runtime.CompilerServices;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.Reviews;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.iOS.Host.Fixtures;

/// <summary>The Reviews tab in each state, with made-up pull requests.</summary>
internal static class ReviewFixtures
{
    private const string Pull = "acme/shop#88";

    private static readonly Computer _studio = new(ComputerId.Create("studio").Value, "studio-mac", "studio-mac.local", "dev");

#pragma warning disable CA2255 // why: the fixtures of a feature add themselves, so that no two features edit one list
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Register() => PhoneFixtures.Register([.. Lists(), .. Pages(), .. Sheets()]);

    private static Screen[] Lists() =>
    [
        new("R1-reviews-queue", static () => Home(static _ => { })),
        new("R1b-reviews-yours", static () => Home(static tab => tab.Turn(yours: true))),
        new("R6-reviews-empty", static () => Home(static _ => { }, ReviewAnswers.State.Empty)),
        new("R6b-reviews-older-sindri", static () => Home(static _ => { }, ReviewAnswers.State.Older)),
        new("R7-reviews-login-needed", static () => Home(static _ => { }, ReviewAnswers.State.NoLogin)),
    ];

    private static Screen[] Pages() =>
    [
        new("R2-review-guide", static () => Home(static tab => _ = Picked(tab, ReviewPart.Guide))),
        new("R3-review-panels", static () => Home(static tab =>
        {
            foreach (var panel in Picked(tab, ReviewPart.Panels).Panels.Where(static p => !p.IsOpen).ToList())
            {
                panel.Toggle.Execute(parameter: null);
            }
        })),
        new("R4-review-diff", static () => Home(static tab => _ = Picked(tab, ReviewPart.Diff))),
        new("R4b-review-diff-wrapped", static () => Home(static tab => Picked(tab, ReviewPart.Diff).Diff.ToggleWrap.Execute(parameter: null))),
    ];

    private static Screen[] Sheets() =>
    [
        new("R5-review-submit", static () => Home(static tab => _ = Write(tab))),
        new("R5b-review-head-moved", static () => Home(static tab => Write(tab).Submit.Execute(parameter: null), ReviewAnswers.State.Moved)),
        new("R5c-review-discard", static () => Home(static tab =>
        {
            _ = Write(tab);
            _ = tab.CloseSheet();
        })),
        new("R5d-review-line", static () => Home(static tab =>
            Picked(tab, ReviewPart.Diff).Diff.Rows.OfType<DiffHunkRow>().First().Comment.Execute(parameter: null))),
        new("R5e-review-merge", static () => Home(static tab => Picked(tab, ReviewPart.Guide).Merge.Execute(parameter: null))),
    ];

    private static PhoneReviewDetailViewModel Picked(ReviewsViewModel tab, ReviewPart part)
    {
        tab.Panes.Pick(Pull);
        var pull = tab.Panes.Beside.OfType<PhoneReviewDetailViewModel>().Single();
        pull.Turn(part);
        return pull;
    }

    private static ReviewSubmitSheetViewModel Write(ReviewsViewModel tab)
    {
        Picked(tab, ReviewPart.Guide).Review.Execute(parameter: null);
        var sheet = (ReviewSubmitSheetViewModel?)tab.Sheet ?? throw new InvalidOperationException("the page wasn't read, so there is nothing to review");
        sheet.Choose(ReviewVerdict.RequestChanges);
        sheet.Body = "The wait has to stop when the shop closes the export.";
        return sheet;
    }

    private static HomeViewModel Home(Action<ReviewsViewModel> then, ReviewAnswers.State state = ReviewAnswers.State.Full)
    {
#pragma warning disable CA2000 // why: a fixture lives as long as the screen that shows it
        var api = new SindriApiClient(new HttpClient(new ReviewAnswers(state)), new NoToken(), TimeProvider.System);
#pragma warning restore CA2000
        var at = new Uri("http://127.0.0.1:7415");
        // why: a fixture reads no secret
        var context = new PhoneTabContext(_studio, api, () => at, new YesOwner(), null!, new StillClock(), static _ => { });
        var tab = new ReviewsViewModel(context);
        var home = new HomeViewModel(_studio, static () => Task.CompletedTask, static () => { }, _ =>
            [.. PhoneTabs.All.Select(k => k.Page(context, k.Id == PhoneTabId.Reviews ? tab : new PendingTab()))]);
        tab.Reload.Execute(parameter: null);
        home.Tab = "Reviews";
        home.Follow(LinkState.Connected(7415));
        then(tab);
        return home;
    }

    private sealed class NoToken : IHumanTokenSource
    {
        public string Location => "nowhere";

        public ValueTask<string?> Read(CancellationToken cancellationToken) => new("made-up");
    }
}
