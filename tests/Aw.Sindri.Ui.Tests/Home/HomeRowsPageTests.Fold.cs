using System.Globalization;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Api.Home;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Home;
using Aw.Sindri.Ui.Views.Controls.Rows;

namespace Aw.Sindri.Ui.Tests.Home;

/// <summary>Home's folded groups, late focus moves and screen reader messages under the headless platform (issue 7234).</summary>
public sealed partial class HomeRowsPageTests
{
    private static HomeRowView[] Sixty() => [.. Enumerable.Range(0, 60).Select(static n => HomePages.Row("r" + n.ToString(CultureInfo.InvariantCulture)))];

    [Fact]
    public Task K_stops_on_a_folded_head_and_Right_unfolds_it() => OnUi(() =>
    {
        var (page, home) = Show(HomePages.Of(HomePages.Row("a"), Moving("m")), HomePages.Now);
        ExpandMoving(home);
        home.Groups[0].IsCollapsed = true;
        Settle(_windows[0]);
        home.FocusRows();
        Settle(_windows[0]);

        Press(Key.K, PhysicalKey.K);
        Assert.Same(Head(page, "Needs you"), Focused());
        Press(Key.Right, PhysicalKey.ArrowRight);

        Assert.False(home.Groups[0].IsCollapsed);
    });

    [Fact]
    public Task A_leaving_head_does_not_take_the_focus_back_from_where_the_person_went() => OnUi(() =>
    {
        var (page, home) = Show(HomePages.Of(HomePages.Row("a"), Moving("m")), HomePages.Now);
        _ = Head(page, "Moving").Focus(NavigationMethod.Tab);
        Settle(_windows[0]);
        var tab = Tabs(page)[0];

        home.Show([HomePages.Of(HomePages.Row("a"))], HomePages.Now);
        _ = tab.Focus(NavigationMethod.Tab);
        Settle(_windows[0]);

        Assert.Same(tab, Focused());
    });

    [Fact]
    public Task A_tab_change_with_60_rows_sends_one_row_count_message() => OnUi(() =>
    {
        var (page, home) = Show(HomePages.Of(Sixty()), HomePages.Now);
        var peer = ControlAutomationPeer.CreatePeerForElement(Named<RowList>(page, "HomeRowList"));
        var messages = 0;
        peer.PropertyChanged += (_, e) => messages += e.Property == AutomationElementIdentifiers.NameProperty ? 1 : 0;

        home.Select(HomeSplit.Work);
        Settle(_windows[0]);

        Assert.Equal(1, messages);
    });

    private static double TopOf(RowList list, string key) =>
        list.GetVisualDescendants().OfType<Row>().Single(r => r.IsVisible && r.DataContext is HomeRowItem item && string.Equals(item.Key, key, StringComparison.Ordinal)).TranslatePoint(default, list)!.Value.Y;

    [Fact]
    public Task Rows_that_arrive_above_leave_the_row_being_read_where_it_is() => OnUi(() =>
    {
        var rows = Sixty();
        var (page, home) = Show(HomePages.Of(rows), HomePages.Now);
        var list = page.GetVisualDescendants().OfType<RowList>().Single();
        list.ScrollTo(400);
        Settle(_windows[0]);
        var before = TopOf(list, "r14");

        Read(home, [HomePages.Row("new1"), HomePages.Row("new2"), .. rows]);

        Assert.Equal(before, TopOf(list, "r14"), 0.5);
    });
}
