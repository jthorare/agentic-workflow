using Aw.Kernel.Testing;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Projects;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Projects;

/// <summary>The Projects tab is a page of its own, and every state of it has a screen for the screen tests and the Mac's pictures.</summary>
[Lane(TestLane.Integration)]
public sealed class ProjectsTabTests
{
    [Fact]
    public void Projects_slot_holds_the_page()
    {
        var home = Assert.IsType<HomeViewModel>(PhoneFixtures.Make("shell-projects"));
        _ = Assert.IsType<ProjectsViewModel>(Assert.Single(home.Pages, static p => p.Id == PhoneTabId.Projects).Model);
    }

    [Theory]
    [InlineData("P1-projects-needs-me")]
    [InlineData("P2-projects-all-folds")]
    [InlineData("P3-project-sheet-detail")]
    [InlineData("P4-project-add-linear")]
    [InlineData("P5-projects-triage")]
    [InlineData("P6-projects-empty")]
    public void Every_state_of_the_tab_has_a_screen(string name) => Assert.True(PhoneFixtures.Has(name));
}
