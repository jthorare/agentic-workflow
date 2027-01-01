using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>The tab bar reads as the approved mockups draw it; Boards is the tab a computer opens on.</summary>
[Lane(TestLane.Unit)]
public sealed class TabOrderTests
{
    [Fact]
    public void The_tabs_are_in_the_order_of_the_approved_mockups() =>
        Assert.Equal(["Boards", "Projects", "Reviews", "Needs You", "Mate", "Wall", "Usage"], PhoneTabs.All.Select(static t => t.Label), StringComparer.Ordinal);

    [Fact]
    public void A_registration_replaces_the_page_but_cannot_move_or_rename_the_slot()
    {
        var registry = new PhoneTabRegistry();
        var view = new object();
        registry.Register(PhoneTabId.Reviews, () => new PhoneTabKind("Other", static _ => new PendingTab(), () => view));
        var tabs = registry.BuildAll(PhoneTabs.All);
        Assert.Equal("Reviews", tabs[2].Label);
        Assert.Equal(PhoneTabId.Reviews, tabs[2].Id);
        Assert.Same(view, tabs[2].View());
        Assert.Equal(["Wall", "Usage"], tabs.Where(static t => t.IsSecondary).Select(static t => t.Label), StringComparer.Ordinal);
    }
}
