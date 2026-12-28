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

    [Theory]
    [InlineData(Key.Enter, PhysicalKey.Enter)]
    [InlineData(Key.Space, PhysicalKey.Space)]
    public Task Enter_and_Space_on_a_head_fold_and_unfold_its_group(Key key, PhysicalKey physical) => OnUi(() =>
    {
        var (page, home) = Show(HomePages.Of(HomePages.Row("a"), Moving("m")), HomePages.Now);
        _ = Head(page, "Needs you").Focus(NavigationMethod.Tab);
        Settle(_windows[0]);

        Press(key, physical);
        Release(key, physical);
        var folded = home.Groups[0].IsCollapsed;
        Press(key, physical);

        Assert.Equal((true, false), (folded, home.Groups[0].IsCollapsed));
        Assert.Same(Head(page, "Needs you"), Focused());
    });

    [Theory]
    [InlineData(Key.Enter, PhysicalKey.Enter)]
    [InlineData(Key.Space, PhysicalKey.Space)]
    public Task A_held_key_on_a_head_folds_its_group_once(Key key, PhysicalKey physical) => OnUi(() =>
    {
        var (page, home) = Show(HomePages.Of(HomePages.Row("a"), Moving("m")), HomePages.Now);
        _ = Head(page, "Needs you").Focus(NavigationMethod.Tab);
        Settle(_windows[0]);

        Press(key, physical);
        Press(key, physical);

        Assert.True(home.Groups[0].IsCollapsed);
    });

    [Theory]
    [InlineData(Key.Enter, PhysicalKey.Enter)]
    [InlineData(Key.Space, PhysicalKey.Space)]
    public Task A_key_up_that_went_elsewhere_does_not_swallow_the_next_press(Key key, PhysicalKey physical) => OnUi(() =>
    {
        var (page, home) = Show(HomePages.Of(HomePages.Row("a"), Moving("m")), HomePages.Now);
        _ = Head(page, "Needs you").Focus(NavigationMethod.Tab);
        Settle(_windows[0]);
        Press(key, physical);

        _ = Tabs(page)[0].Focus(NavigationMethod.Tab);
        Settle(_windows[0]);
        _ = Head(page, "Needs you").Focus(NavigationMethod.Tab);
        Settle(_windows[0]);
        Press(key, physical);

        Assert.False(home.Groups[0].IsCollapsed);
    });

    private void Release(Key key, PhysicalKey physical)
    {
        _windows[0].KeyRelease(key, RawInputModifiers.None, physical, keySymbol: null);
        Settle(_windows[0]);
    }

    [Fact]
    public Task Enter_on_a_row_folds_nothing() => OnUi(() =>
    {
        var (_, home) = Show(HomePages.Of(HomePages.Row("a"), Moving("m")), HomePages.Now);
        home.FocusRows();
        Settle(_windows[0]);

        Press(Key.Enter, PhysicalKey.Enter);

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

    [Fact]
    public Task Rows_that_arrive_above_keep_the_scroll_offset() => OnUi(() =>
    {
        var rows = Sixty();
        var (page, home) = Show(HomePages.Of(rows), HomePages.Now);
        var list = page.GetVisualDescendants().OfType<RowList>().Single();
        list.ScrollTo(400);
        Settle(_windows[0]);

        Read(home, [HomePages.Row("new1"), HomePages.Row("new2"), .. rows]);

        Assert.Equal(400, list.GetVisualDescendants().OfType<ScrollViewer>().First().Offset.Y, 0.5);
    });
}
