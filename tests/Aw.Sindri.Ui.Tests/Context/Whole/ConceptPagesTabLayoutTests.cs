using System.Globalization;
using System.Net;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Context;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Context.Whole;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Shell;

namespace Aw.Sindri.Ui.Tests.Context.Whole;

/// <summary>
/// The Pages tab of an opened concept as drawn (#4651): the member list and its pager are gone under the tab row, the section is as wide as the stage,
/// no drawn line starts with a separator, and the gap under the buttons is the gap between two pages. Read from the real Context page at 1280 and 1000 px.
/// </summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class ConceptPagesTabLayoutTests : FrameHost
{
    private const string ConceptId = "concept:scheduling";
    private const string PagesTab = "pages";
    private const string Submit = "action:submit";
    private const string LongAction = "Submit schedule";
    private const string CodeFile = "SubmitButton.tsx";
    private const string FirstPage = "Time-off request";
    private const string SecondPage = "Schedule week";
    private const char Separator = '·';

    private static readonly string[] _pageKeys = ["surface:screen/time-off", "surface:screen/week", "surface:screen/availability"];

    // The member list's own parts: the list and its pager row.
    private static readonly string[] _listParts = ["WholeAreaList", "WholeAreaPrevious"];

    // The other concepts the long action is also in: its detail line is longer than any stage is wide, so it wraps at 1000 and at 1280 px, before and after a fix.
    private static readonly (string Key, string Label)[] _alsoIn =
    [
        ("concept:approvals", "Approval workflow for managers and team leads"),
        ("concept:attendance", "Time and attendance records for hourly staff"),
        ("concept:payroll", "Payroll export and month end reconciliation"),
        ("concept:forecasts", "Staffing forecasts for the coming quarter"),
        ("concept:notices", "Notifications by email and by text message"),
        ("concept:compliance", "Compliance with rest periods and overtime rules"),
    ];

    // The concept-open golden, typed: the base both answers are made from.
    private static WholeMapView Golden() =>
        AwJson.Deserialize<WholeMapView>(Encoding.UTF8.GetBytes(GoldenFiles.Api("context-whole", "concept-open")), SindriApiClient.Json).Value;

    private static WholeNode Node(string area, string key, string label, bool owner = false) =>
        new(key, label, key[..key.IndexOf(':', StringComparison.Ordinal)], area, [], "trusted", owner ? "human" : "deterministic", 1, Confirmed: owner, Repo: "aw-split-panes", Owner: owner);

    private static WholeEdge Edge(string from, string type, string to) => new(from, to, type, $"edge:{from}>{to}", "deterministic", 1, Confirmed: false);

    private static RouteAnswer Json(WholeMapView view) => new(HttpStatusCode.OK, Encoding.UTF8.GetString(AwJson.Serialize(view, SindriApiClient.Json)));

    // The concept's member list as the server answers a read with a tab: the members as nodes, no edges, the keys of the concept's pages, and two pages of members so the pager shows.
    private static WholeMapView List(string tab)
    {
        var map = Golden();
        var area = map.Areas[0].Key;
        WholeNode[] members =
        [
            Node(area, "code:web/src/schedule/SubmitButton.tsx", CodeFile),
            Node(area, "feature:shifts", "Shifts"),
            Node(area, "code:web/src/schedule/WeekGrid.tsx", "WeekGrid.tsx"),
            Node(area, "feature:swaps", "Swaps"),
            Node(area, "code:api/src/schedule/TimeOffController.cs", "TimeOffController.cs"),
            Node(area, "record:adr/0007-approve-before-publishing", "ADR 7: approve before publishing"),
        ];
        var shown = string.Equals(tab, "all", StringComparison.Ordinal) ? members : [.. members.Where(n => string.Equals(n.Kind, tab, StringComparison.Ordinal))];
        return map with { Nodes = shown, Edges = [], ConceptList = new WholeConceptList(tab, 1, 2, 60, 3, 2, 1), Pages = _pageKeys };
    }

    // The concept's own map as the server answers a read without a tab: three pages with their actions. Submit schedule is on Schedule week, has one decision, a code file
    // and is also in six other concepts.
    private static WholeMapView Own()
    {
        var map = Golden();
        var area = map.Areas[0].Key;
        return map with
        {
            Nodes =
            [
                Node(area, ConceptId, "Self scheduling", owner: true),
                Node(area, "decision:approve-first", "Approve before publishing"),
                Node(area, "surface:screen/time-off", FirstPage, owner: true), Node(area, "action:send", "Send a request", owner: true),
                Node(area, "surface:screen/week", SecondPage), Node(area, Submit, LongAction), Node(area, "action:copy", "Copy last week"),
                Node(area, "surface:screen/availability", "Availability"), Node(area, "action:save", "Save availability"),
                Node(area, "code:web/src/schedule/SubmitButton.tsx", CodeFile),
                .. _alsoIn.Select(c => Node(area, c.Key, c.Label)),
            ],
            Edges =
            [
                Edge("decision:approve-first", "decides", Submit),
                Edge("action:send", "on", "surface:screen/time-off"),
                Edge(Submit, "on", "surface:screen/week"), Edge("action:copy", "on", "surface:screen/week"),
                Edge("action:save", "on", "surface:screen/availability"),
                Edge("code:web/src/schedule/SubmitButton.tsx", "implements", Submit),
                .. _alsoIn.Select(static c => Edge(Submit, "expresses", c.Key)),
            ],
            Pages = _pageKeys,
            ConceptList = null,
        };
    }

    // The Context page with the concept opened from its card: the member list, with its tab row and its pager, is on the stage.
    private async Task<(ShellWindow Window, ShellViewModel Shell)> Opened(int width)
    {
        Server.ContextConceptsAnswer = _ => AConcepts.Served(AConcepts.Ok([AConcepts.Concept(ConceptId, "Self scheduling", "People pick and swap shifts.", features: 2, records: 1, decisions: 1, code: 3)]));
        Server.WholeMapAnswer = q => q.Concept is null ? ContextAnswers.WholeMap(q) : q.ConceptTab is { } tab ? Json(List(tab)) : Json(Own());
        var (window, shell) = await Connected(width: width, height: 900);
        shell.GoTo(PageId.Context);
        await Until(window, () => shell.Context.ShowWhole || shell.Context.ShowConcepts, "setup: the Context page never showed its map or its concepts");
        Settle(window);

        await shell.Context.OpenConcept(ConceptId, Token);
        await Until(
            window,
            () => shell.Context.Whole.IsConceptList && shell.Context.Whole.Items.Count > 0 && Visible(window, "WholeAreaListHost") && _listParts.All(name => Visible(window, name)),
            "setup: the opened concept never showed its member list with its pager");
        Settle(window);
        return (window, shell);
    }

    // The same stage after the Pages tab was pressed and its section listed the three pages; Stage is the width the member list had before the press.
    private async Task<(ShellWindow Window, Control Section, double Stage)> OnPages(int width)
    {
        var (window, _, section, stage) = await OnPagesWithShell(width);
        return (window, section, stage);
    }

    private async Task<(ShellWindow Window, ShellViewModel Shell, double Stage)> OnPagesIn(int width)
    {
        var (window, shell, _, stage) = await OnPagesWithShell(width);
        return (window, shell, stage);
    }

    private async Task<(ShellWindow Window, ShellViewModel Shell, Control Section, double Stage)> OnPagesWithShell(int width)
    {
        var (window, shell) = await Opened(width);
        var stage = Named<Control>(window, "WholeAreaListHost").Bounds.Width;

        shell.Context.Whole.ChooseTab(PagesTab);
        await Until(
            window,
            () => shell.Context.Whole.ShowPages && shell.Context.Whole.Pages.Rows.Count == _pageKeys.Length && Visible(window, "WholePages"),
            "setup: the Pages tab never showed the section with its three pages");
        for (var turn = 0; turn < 20; turn++)
        {
            await Task.Delay(1, Token);
            Settle(window);
        }

        return (window, shell, Named<Control>(window, "WholePages"), stage);
    }

    // One drawn line of text: its words, where it starts and its band, in the coordinates of the control asked for.
    private readonly record struct DrawnLine(string Text, double Left, double Top, double Height)
    {
        public double Centre => Top + (Height / 2);
    }

    // The lines a text block draws, read from its text layout, so a block of runs counts like a block of plain text; an empty line is skipped.
    private static IEnumerable<DrawnLine> LinesOf(TextBlock block, Visual within)
    {
        var at = block.TranslatePoint(default, within)!.Value;
        var top = at.Y + block.Padding.Top;
        foreach (var line in block.TextLayout.TextLines)
        {
            var text = string.Concat(line.TextRuns.Select(static run => run.Text.ToString()));
            if (!string.IsNullOrWhiteSpace(text))
            {
                yield return new DrawnLine(text.Trim(), at.X + block.Padding.Left + line.Start, top, line.Height);
            }

            top += line.Height;
        }
    }

    // Every line of text that shows inside a control.
    private static DrawnLine[] Lines(Visual scope, Visual within) =>
        [.. scope.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible).SelectMany(t => LinesOf(t, within))];

    // The line each drawn row of text starts with: lines whose centres are less than half a line apart share a row, and the leftmost one starts it.
    // It reads positions only, so a row made of two text blocks, of one block of runs or of a wrapped block all count the same way.
    private static string[] RowStarts(DrawnLine[] lines)
    {
        List<DrawnLine> starts = [];
        foreach (var line in lines.OrderBy(static l => l.Centre))
        {
            if (starts.Count == 0 || line.Centre - starts[^1].Centre >= Math.Min(line.Height, starts[^1].Height) / 2)
            {
                starts.Add(line);
            }
            else if (line.Left < starts[^1].Left)
            {
                starts[^1] = line;
            }
        }

        return [.. starts.Select(static l => l.Text)];
    }

    private static double Bottom(Control control, Visual within) => control.TranslatePoint(default, within)!.Value.Y + control.Bounds.Height;

    // Where the name of a page row starts, from the top of the section.
    private static double NameTop(Control page, Visual within, string name)
    {
        DrawnLine[] named = [.. Lines(page, within).Where(l => string.Equals(l.Text, name, StringComparison.Ordinal))];
        Assert.True(named.Length > 0, "setup: no page row draws the name " + name);
        return named[0].Top;
    }

    // Where the last thing a page row shows ends: its lowest text or button.
    private static double ContentBottom(Control page, Visual within) =>
        page.GetVisualDescendants().OfType<Control>().Where(static c => c is TextBlock or Button && c.IsEffectivelyVisible).Max(c => Bottom(c, within));

    [Theory]
    [InlineData(1280)]
    [InlineData(1000)]
    public Task With_Pages_chosen_the_member_list_and_its_pager_are_gone_under_the_tab_row(int width) => OnUi(async () =>
    {
        var (window, _, _) = await OnPages(width);

        Assert.True(Visible(window, "WholeConceptTabs"), "the tab row is gone with Pages chosen");
        string[] shown = [.. _listParts.Where(name => Visible(window, name))];
        Assert.True(shown.Length == 0, "with Pages chosen the member list still shows: " + string.Join(", ", shown));
    });

    // Issue 4653: the Pages host is a Grid over the whole stage and its first row is a spacer as tall as the tab row. A click on a tab must reach the tab: the spacer and the Grid paint nothing, so they are not hit.
    [Fact]
    public Task With_Pages_chosen_a_click_on_the_Code_tab_reaches_the_tab_row() => OnUi(async () =>
    {
        var (window, shell, _) = await OnPagesIn(1280);
        var tabs = Named<ItemsControl>(window, "WholeConceptTabs");
        var code = tabs.GetVisualDescendants().OfType<Button>().Single(b => b.DataContext is ConceptTabItem item && string.Equals(item.Key, "code", StringComparison.Ordinal));
        var centre = code.TranslatePoint(new Point(code.Bounds.Width / 2, code.Bounds.Height / 2), window)!.Value;

        var hit = window.InputHitTest(centre) as Visual;

        Assert.True(shell.Context.Whole.ShowPages, "setup: Pages is not the chosen tab");
        Assert.True(hit is not null && (ReferenceEquals(hit, tabs) || hit.GetVisualAncestors().Contains(tabs)), $"a click at {centre} on the Code tab lands on {hit?.GetType().Name ?? "nothing"}, not in the tab row");
    });

    [Theory]
    [InlineData(1280)]
    [InlineData(1000)]
    public Task The_section_is_as_wide_as_the_stage(int width) => OnUi(async () =>
    {
        var (_, section, stage) = await OnPages(width);
        Assert.True(stage > 520, string.Create(CultureInfo.InvariantCulture, $"setup: the stage is {stage:0} px wide in a {width} px window, too close to the old 440 px panel to tell them apart"));

        var box = section.GetVisualDescendants().OfType<Border>().FirstOrDefault();   // the box the section draws; a stretched host around a narrow box is still a narrow section
        var drawn = Math.Min(section.Bounds.Width, box?.Bounds.Width ?? section.Bounds.Width);

        Assert.True(Math.Abs(stage - drawn) <= 40, string.Create(CultureInfo.InvariantCulture, $"the section is {drawn:0} px wide on a {stage:0} px stage"));
    });

    [Theory]
    [InlineData(1280)]
    [InlineData(1000)]
    public Task No_drawn_line_of_the_section_starts_with_a_separator(int width) => OnUi(async () =>
    {
        var (_, section, _) = await OnPages(width);
        var lines = Lines(section, section);
        DrawnLine[] name = [.. lines.Where(static l => l.Text.StartsWith(LongAction, StringComparison.Ordinal))];
        DrawnLine[] tail = [.. lines.Where(static l => l.Text.Contains(CodeFile, StringComparison.Ordinal))];
        Assert.True(name.Length > 0 && tail.Length > 0, "setup: the section does not draw the action " + LongAction + " with its code file");
        Assert.True(tail[^1].Top > name[0].Centre, "setup: the long detail of " + LongAction + " fits on one line, so nothing wraps");

        string[] bad = [.. RowStarts(lines).Where(static t => t.StartsWith(Separator))];

        Assert.True(bad.Length == 0, "a drawn line starts with a separator: " + string.Join(" | ", bad));
    });

    [Theory]
    [InlineData(1280)]
    [InlineData(1000)]
    public Task The_gap_under_the_buttons_is_the_gap_between_two_pages(int width) => OnUi(async () =>
    {
        var (_, section, _) = await OnPages(width);
        var rows = Named<ItemsControl>(section, "PagesRows");
        Control[] pages = [.. Enumerable.Range(0, 2).Select(rows.ContainerFromIndex).OfType<Control>()];
        var newPage = Named<Button>(section, "PagesNewPage");
        Assert.True(pages.Length == 2 && newPage.IsEffectivelyVisible, "setup: the section does not draw two page rows under its New page button");

        var under = NameTop(pages[0], section, FirstPage) - Bottom(newPage, section);
        var between = NameTop(pages[1], section, SecondPage) - ContentBottom(pages[0], section);
        Assert.True(under > 0 && between > 0, string.Create(CultureInfo.InvariantCulture, $"setup: the first page is not under the buttons ({under:0.#} px) or the second not under the first ({between:0.#} px)"));

        Assert.True(Math.Abs(under - between) <= 2, string.Create(CultureInfo.InvariantCulture, $"the gap under the buttons is {under:0.#} px, the gap between two pages is {between:0.#} px"));
    });
}
