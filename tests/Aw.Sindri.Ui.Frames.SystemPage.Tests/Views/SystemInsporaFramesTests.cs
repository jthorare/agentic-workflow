using System.Net;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Frames.SystemPage.Tests.Views;

/// <summary>The System page's visual pass (#2779): one display number, section titles on borderless 24 px cards, and the Context index backlog as ticks.</summary>
[Lane(TestLane.Integration)]
public sealed class SystemInsporaFramesTests : FrameHost
{
    private const string Typical = """{"sources":[{"source":"github","phase":"live","usable":true,"complete":false,"lastSync":null,"lastCode":null,"pull":"running","records":200,"lastCommit":"2026-10-11T11:57:00Z"}],"concepts":{"enabled":true,"concepts":10,"multiSource":2,"queued":0,"covered":20,"embedded":30,"pending":30,"coverage":0.5,"watermark":1,"code":null}}""";

    // A first run: nothing pulled, nothing embedded, so the backlog bar has no records to draw (the default fake answer has 562).
    private const string Empty = """{"sources":[],"concepts":{"enabled":true,"concepts":0,"multiSource":0,"queued":0,"covered":0,"embedded":0,"pending":0,"coverage":0,"watermark":0,"code":null}}""";

    private const string Behind = "orchard: code index is behind main; code-index-main-move rebuilds it on its next tick";
    private const string Diagnostic = "SND-CODEIDX-014";

    [Theory]
    [InlineData(1000)]
    [InlineData(1728)]
    public Task Live_lag_leads_dated_map_history_and_clears_on_recovery(int width) => OnUi(async () =>
    {
        Server.MapPublishAnswer = new RouteAnswer(HttpStatusCode.OK,
            """{"state":"published","word":"published","reason":"TimedOut","stale":false,"staleRepos":[],"version":14,"publishedAt":"2026-12-16T16:15:00Z","until":null,"lines":["Map v14 waited out its wait; the code index has caught up."]}""");
        Server.Current = A.Status() with { Health = new HealthView("degraded", [new HealthProblemView(Diagnostic, Behind)], "Sindri is degraded: the code index for orchard is behind main.") };
        Server.CodeIndexStatusAnswer = IndexAnswer(behind: true);
        var (window, shell) = await Connected(s => s.Health.ContextMap.IsVisible && s.Health.ViewReads > 0, width, 1000);
        window.RequestedThemeVariant = ThemeVariant.Dark;
        shell.GoTo(PageId.System);
        var name = "system-publication-" + width.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Frame(window, name + "-behind", prefix: "");
        var overview = Named<StackPanel>(window, "OverviewPanel");
        var history = Named<Border>(overview, "ContextMapPanel");
        var stale = VisibleWords(overview);
        var publication = VisibleWords(history);
        var mapY = history.TranslatePoint(default, window)?.Y;
        var codeY = overview.GetVisualDescendants().OfType<TextBlock>()
            .FirstOrDefault(t => t.IsEffectivelyVisible && string.Equals(t.Text, Diagnostic, StringComparison.Ordinal))?.TranslatePoint(default, window)?.Y;

        Server.Current = A.Status() with { Health = new HealthView("healthy", []) };
        Server.CodeIndexStatusAnswer = IndexAnswer(behind: false);
        await shell.Health.Refresh(Token);
        await shell.Health.RefreshViews(A.Record().Url, Token);
        Frame(window, name + "-recovered", prefix: "");

        Assert.True(codeY >= 0 && codeY < mapY && codeY < window.ClientSize.Height, "Show the live diagnostic above the publication in the first viewport");
        Assert.Contains(Behind, stale, StringComparison.Ordinal);
        Assert.Equal(2, stale.Split("behind main", StringSplitOptions.None).Length);
        Assert.DoesNotContain("Degraded", stale, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Context map", publication, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("v14", publication, StringComparison.Ordinal);
        Assert.Contains("2026-12-16", publication, StringComparison.Ordinal);
        Assert.DoesNotContain("has caught up", publication, StringComparison.Ordinal);
        Assert.Equal(publication, VisibleWords(history));
        var recovered = VisibleWords(overview);
        Assert.DoesNotContain(Diagnostic, recovered, StringComparison.Ordinal);
        Assert.DoesNotContain("behind main", recovered, StringComparison.Ordinal);
    });

    private static string VisibleWords(Control within) =>
        string.Join(' ', within.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));

    private static RouteAnswer IndexAnswer(bool behind)
    {
        var health = behind
            ? $$"""{"repo":"orchard","state":"stale","paused":false,"needsLook":true,"lookWords":"{{Behind}}"}"""
            : """{"repo":"orchard","state":"ok","paused":false,"needsLook":false,"lookWords":null}""";
        return new RouteAnswer(HttpStatusCode.OK,
            $$"""{"repos":[{"repo":"orchard","state":"ok","commit":"abcdef0123456789abcdef0123456789abcdef01","builtAt":"2026-01-01T00:00:00Z","layers":[{"layer":"structure","state":"ok","code":null,"detail":"ok"}],"counts":null}],"health":[{{health}}]}""");
    }

    [Theory]
    [InlineData(1280, true)]
    [InlineData(1280, false)]
    [InlineData(1000, true)]
    [InlineData(1000, false)]
    public Task The_page_has_one_display_number_section_titles_and_borderless_cards(double width, bool typical) => OnUi(async () =>
    {
        Server.IndexStatusAnswer = new RouteAnswer(HttpStatusCode.OK, typical ? Typical : Empty);

        var (window, shell) = await Connected(width: width);
        shell.GoTo(PageId.System);
        Settle(window);

        var overview = Named<StackPanel>(window, "OverviewPanel");
        var displays = overview.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Classes.Contains("display")).ToList();
        _ = Assert.Single(displays);
        Assert.Equal("HeadlineWord", displays[0].Name);

        var panels = overview.GetVisualDescendants().OfType<Border>().Where(b => b.IsEffectivelyVisible && b.Classes.Contains("panel")).ToList();
        Assert.NotEmpty(panels);
        Assert.All(panels, p =>
        {
            Assert.Equal(new Thickness(0), p.BorderThickness);
            var inset = p.Child is Border section && section.Classes.Contains("section") ? section.Padding : p.Padding;   // why: a card's inset is on its section (#2842); the headline carries its own
            Assert.Equal(new Thickness(24), inset);
        });

        var titles = overview.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Classes.Contains("section-title")).ToList();
        Assert.NotEmpty(titles);
        Assert.All(titles, t => Assert.Equal(15, t.FontSize));
        Assert.Equal(typical, Visible(window, "ContextIndexBacklog"));

        Frame(window, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"system-inspora-{width:0}-{(typical ? "typical" : "empty")}"), prefix: "");

        var indexPanel = Named<Control>(window, "ContextIndexPanel");
        indexPanel.BringIntoView();   // why: the card with the backlog bar sits below the first 800 px
        Settle(window);
        if (typical)
        {
            BacklogEndsInsideTheCard(window, indexPanel);
        }

        Frame(window, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"system-inspora-{width:0}-{(typical ? "typical" : "empty")}-index"), prefix: "");
    });

    // #2905: the cards fill the row. At 1280 two fixed 440 px cards ended at 892 of 1232 and left a 340 px strip. Now every full row ends
    // within 24 px of the content edge, as many columns as fit at 420 px or more (the 356 px backlog bar + the 24 px insets need 404).
    [Theory]
    [InlineData(1000, 2)]
    [InlineData(1280, 2)]
    [InlineData(1440, 3)]
    public Task The_cards_fill_each_row_to_the_content_edge(double width, int columns) => OnUi(async () =>
    {
        Server.IndexStatusAnswer = new RouteAnswer(HttpStatusCode.OK, Typical);

        var (window, shell) = await Connected(width: width);
        shell.GoTo(PageId.System);
        Settle(window);

        var overview = Named<StackPanel>(window, "OverviewPanel");
        var cards = Named<Panel>(window, "SystemCards").Children.Where(c => c.IsVisible).ToList();
        var culture = System.Globalization.CultureInfo.InvariantCulture;

        // The shots come before the asserts, so the same test shoots main's layout too (the before frames of #3098).
        Frame(window, string.Create(culture, $"system-grid-{width:0}"), prefix: "gh2905-");
        var scroll = overview.FindAncestorOfType<ScrollViewer>();
        Assert.NotNull(scroll);
        scroll.ScrollToEnd();
        Settle(window);
        Frame(window, string.Create(culture, $"system-grid-{width:0}-end"), prefix: "gh2905-");
        scroll.Offset = default;
        Settle(window);

        Assert.True(cards.Count > columns, string.Create(culture, $"{cards.Count} cards, too few to fill a row of {columns}"));
        var rows = cards.Select(c => (Card: c, At: c.TranslatePoint(default, overview)!.Value))
            .GroupBy(c => Math.Round(c.At.Y, MidpointRounding.AwayFromZero)).Select(r => r.ToList()).ToList();
        Assert.Equal(columns, rows[0].Count);
        var edge = overview.Bounds.Width;
        foreach (var row in rows.Where(r => r.Count == columns))
        {
            var (card, at) = row.MaxBy(c => c.At.X);
            var right = at.X + card.Bounds.Width;
            Assert.True(Math.Abs(edge - right) <= 24, string.Create(culture, $"a row of {columns} ends at {right}, the content edge is {edge}"));
        }

        Assert.All(cards, c => Assert.True(c.Bounds.Width >= 404, string.Create(culture, $"{c.Name} is {c.Bounds.Width} wide, under the 404 the backlog bar needs")));
    });

    // The ticks and their caption end inside the card's 24 px inset (side by side, the caption ran past the card and was clipped).
    private static void BacklogEndsInsideTheCard(Window window, Control indexPanel)
    {
        var ticks = Named<Control>(window, "ContextIndexTicks");
        var caption = Named<TextBlock>(window, "ContextIndexBacklogText");
        var ticksRight = ticks.TranslatePoint(new Point(ticks.Bounds.Width, 0), indexPanel)!.Value.X;
        var captionRight = caption.TranslatePoint(new Point(caption.TextLayout.Width, 0), indexPanel)!.Value.X;
        var limit = indexPanel.Bounds.Width - 24;
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        Assert.True(ticksRight <= limit + 0.5, string.Create(culture, $"ticks end at {ticksRight}, the card's content ends at {limit}"));
        Assert.True(captionRight <= limit + 0.5, string.Create(culture, $"caption ends at {captionRight}, the card's content ends at {limit}"));
    }
}
