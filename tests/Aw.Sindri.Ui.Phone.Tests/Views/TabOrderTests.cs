using Aw.Kernel.Testing;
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
    public void The_closed_phone_keeps_the_last_two_tabs_under_More() =>
        Assert.Equal(["Wall", "Usage"], PhoneTabs.All.Where(static t => t.IsSecondary).Select(static t => t.Label), StringComparer.Ordinal);
}
