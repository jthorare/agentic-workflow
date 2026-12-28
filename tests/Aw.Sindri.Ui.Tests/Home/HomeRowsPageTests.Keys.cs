using Avalonia.Input;
using Aw.Sindri.Ui.ViewModels.Home;

namespace Aw.Sindri.Ui.Tests.Home;

/// <summary>The keys of the split strip (home spec §7.4): Left and Right switch splits while the focus is on a tab, and the focus goes along.</summary>
public sealed partial class HomeRowsPageTests
{
    [Fact]
    public Task Left_and_Right_on_a_tab_switch_splits_and_take_the_focus() => OnUi(() =>
    {
        var (page, home) = Show("fixture");
        Assert.True(Tabs(page)[0].Focus(NavigationMethod.Tab));

        Press(Key.Right, PhysicalKey.ArrowRight);
        Assert.Equal((HomeSplit.Reviews, true), (home.Split, ReferenceEquals(Focused(), Tabs(page)[1])));

        Press(Key.Left, PhysicalKey.ArrowLeft);
        Assert.Equal((HomeSplit.All, true), (home.Split, ReferenceEquals(Focused(), Tabs(page)[0])));
    });

    [Fact]
    public Task A_split_key_takes_the_focus_of_a_tab_to_the_new_one() => OnUi(() =>
    {
        var (page, home) = Show("fixture");
        Assert.True(Tabs(page)[0].Focus(NavigationMethod.Tab));

        Assert.True(home.PressSplitKey("4"));
        Settle(_windows[0]);

        Assert.Same(Tabs(page)[3], Focused());
    });
}
