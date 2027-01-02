using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Layout;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>
/// The card picked on the open phone stays picked over a fold with a note up (issue 6642), also when it lies below the strip of the list that
/// shows under the note, and a person who then scrolls the list still counts.
/// </summary>
public sealed partial class LargestTextScrollTests
{
    // what the closed page shows of the list under the note
    private const double Strip = 100;

    private const double Shorter = 150;

    [Theory]
    [InlineData(1.94)]
    [InlineData(2.35)]
    [InlineData(Largest)]
    public Task The_card_picked_below_the_strip_stays_picked_over_a_fold(double text) => OnFoldedList(text, (window, view) =>
    {
        Resize(window, open: true);

        Assert.Equal("Title of DEC-3", Chosen(view));
    });

    // why: the phone's own scroll after a fold, which picks the card in the strip, is not met headless (seen in the simulator). This is the rule
    // it breaks. A scroll by hand can't be told from that one, so here it keeps the pick too.
    [Theory]
    [InlineData(1.94)]
    [InlineData(2.35)]
    [InlineData(Largest)]
    public Task Under_a_note_at_the_top_of_a_long_page_a_scroll_of_the_list_picks_no_other_card(double text) => OnFoldedList(text, (window, view) =>
    {
        ScrollListToItsStart(window, view);

        Resize(window, open: true);

        Assert.Equal("Title of DEC-3", Chosen(view));
    });

    [Fact]
    public Task A_scroll_of_the_list_by_hand_past_the_note_still_counts() => OnFoldedList(2.35, (window, view) =>
    {
        var page = view.GetVisualDescendants().OfType<PageScroll>().Single();
        Turn(window, new Point(window.Width / 2, window.Height / 2), -1, () => page.Offset.Y >= page.Extent.Height - page.Viewport.Height - Edge);
        // why: low enough that the list at its start no longer shows the picked card
        window.Height -= Shorter;
        Settle();
        ScrollListToItsStart(window, view);

        Resize(window, open: true);

        Assert.Equal("Title of DEC-1", Chosen(view));
    });

    private static ScrollViewer ListOf(Control view) =>
        view.GetVisualDescendants().OfType<ItemsControl>().Single(static i => string.Equals(i.Name, "Stacked", StringComparison.Ordinal))
            .GetVisualAncestors().OfType<ScrollViewer>().First();

    private static void ScrollListToItsStart(Window window, NeedsYouView view)
    {
        var list = ListOf(view);
        Turn(window, Seen(list, window).Center, 1, () => list.Offset.Y <= Edge);
    }

    private static string Chosen(Control view) =>
        ((ListRow)view.GetVisualDescendants().OfType<Button>()
            .Single(static b => b.IsEffectivelyVisible && b.Classes.Contains("row") && b.DataContext is ListRow { IsOn: true }).DataContext!).Title;

    // Three short cards on the open phone, the last one picked, a note up, then the phone closed so far that a strip of the list shows.
    private static Task<bool> OnFoldedList(double text, Action<Window, NeedsYouView> then) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(LargestTextScrollTests).Assembly).Dispatch(
        async () =>
        {
            var resources = Application.Current!.Resources;
            PhoneTextScale.Apply(resources, text);
            using var sindri = new CannedSindri();
            using var http = new HttpClient(sindri);
            try
            {
                var (window, view) = await ThreeCards(sindri, http);
                var note = view.GetVisualDescendants().OfType<TapNoteView>().Single(static n => n.IsEffectivelyVisible);
                note.Measure(new Size(381, double.PositiveInfinity));
                var height = note.DesiredSize.Height + Strip;

                (window.Width, window.Height) = (381, height);
                Settle();
                Settle();

                OnlyAStripShowsAndThePickIsBelowIt(window, view, note);
                then(window, view);
                window.Close();
            }
            finally
            {
                PhoneTextScale.Apply(resources, 1);
            }

            return true;
        },
        TestContext.Current.CancellationToken);

    private static async Task<(Window Window, NeedsYouView View)> ThreeCards(CannedSindri sindri, HttpClient http)
    {
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var api = RemoteSindri.Client(http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, clock);
        var tab = new NeedsYouViewModel(api, static () => RemoteSindri.Address(5000), new FakeAppLock(), clock);
        var rows = string.Join(',', Waits.Row("DEC-1", risky: false), Waits.Row("DEC-2", risky: false), Waits.Row("DEC-3", risky: false));
        sindri.On(Waits.Rows, $$$"""{"rows":[{{{rows}}}],"empty":null,"asOf":{"cursor":1,"ledgerHead":1,"projectedAt":null,"rebuilding":false,"stalled":false}}""");
        sindri.On("GET /sindri/decisions", Waits.NoDecisions);
        await tab.Load();
        var view = new NeedsYouView { DataContext = tab };
        var window = new Window { Width = 866, Height = 669, Content = view };
        window.Show();
        Settle();
        tab.Refused.Text = string.Join(' ', Enumerable.Repeat("The list moved just as you tapped, so your answer wasn't sent. Tap again.", 2));
        Settle();
        Assert.Equal("Title of DEC-3", PickLast(view));
        return (window, view);
    }

    // why: without these the pick would stay for a reason that has nothing to do with the fault
    private static void OnlyAStripShowsAndThePickIsBelowIt(Window window, NeedsYouView view, TapNoteView note)
    {
        var page = view.GetVisualDescendants().OfType<PageScroll>().Single();
        Assert.True(page.Extent.Height > page.Viewport.Height + Edge && page.Offset.Y <= Edge, "the page is not long, or not at its start");
        Assert.InRange(window.Height - Area(note, window).Bottom, Reach, 3 * Reach);
        var titles = view.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible && t.Text?.StartsWith("Title of ", StringComparison.Ordinal) == true).ToList();
        var picked = titles.SingleOrDefault(static t => string.Equals(t.Text, "Title of DEC-3", StringComparison.Ordinal));
        // why: a card that far from the strip may not be made at all
        Assert.True(picked is null || Seen(picked, window).Height <= 0, $"the picked card shows {(picked is null ? default : Seen(picked, window))}");
    }
}
