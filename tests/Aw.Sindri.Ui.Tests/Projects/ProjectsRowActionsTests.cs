using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Projects;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Projects;
using static Aw.Sindri.Ui.Tests.Projects.ProjectsFixture;

namespace Aw.Sindri.Ui.Tests.Projects;

/// <summary>Single-key actions on a focused project row (#2962, amended for #2978 and #3717 rows): S state picker, H hide/unhide confirm, E edit notes, Shift+O open link, Delete/Backspace ask remove.</summary>
[Lane(TestLane.Unit)]
public sealed class ProjectsRowActionsTests
{
    private const string Checkout = "linear:project/00000000-0000-4000-8000-000000000001";
    private const string Kitchen = "prj_0000000000000000000000000F";
    private const string Mobile = "prj_00000000000000000000000008";
    private const string HiddenLed = "linear:project/00000000-0000-4000-8000-000000000002";

    private readonly ProjectsFixture _f = new();
    private readonly FakeLauncher _launcher = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<ProjectsPageViewModel> Shown()
    {
        var page = new ProjectsPageViewModel(_f.Server, _f.Clock, _launcher);
        page.SetView(ProjectView.All);
        page.SetGrouping(ProjectGrouping.None);
        page.SetShown(shown: true);
        await page.Refresh(Url, Token);
        return page;
    }

    [Fact]
    public async Task S_on_a_focused_attached_row_opens_state_picker_and_arrows_and_Enter_save_it()
    {
        var page = await Shown();
        var spoken = new List<string>();
        var focused = new List<ProjectFocusEventArgs>();
        page.AnnouncementRequested += (_, e) => spoken.Add(e.Value);
        page.FocusRequested += (_, e) => focused.Add(e);
        Assert.True(page.Select(Mobile));

        Assert.True(page.Press("S"));
        Assert.True(page.RowAction.IsOpen);
        Assert.True(page.RowAction.IsStatePicker);
        Assert.True(page.RowAction.CanPickState);
        Assert.False(page.RowAction.IsLinearOwnedState);
        Assert.Equal("paused", page.RowAction.Picked?.Value);

        page.RowAction.Move(-1);
        Assert.Equal("inProgress", page.RowAction.Picked?.Value);

        await page.RowAction.Confirm(Token);

        Assert.False(page.RowAction.IsOpen);
        var (route, body) = Assert.Single(_f.Server.ProjectWrites);
        Assert.Equal((ProjectRoutes.Change(Mobile), new ProjectChange(Version: 1, State: "inProgress")), (route, body));
        Assert.Contains("Mobile app saved", spoken, StringComparer.Ordinal);
        Assert.Contains(focused, e => e.Target == ProjectFocus.Card && string.Equals(e.CardId, Mobile, StringComparison.Ordinal));
    }

    [Fact]
    public async Task S_state_picker_typing_filters_choices_and_Esc_closes_without_writing_and_keeps_focus_on_row()
    {
        var page = await Shown();
        var focused = new List<ProjectFocusEventArgs>();
        page.FocusRequested += (_, e) => focused.Add(e);
        Assert.True(page.Select(Kitchen));

        Assert.True(page.Press("S"));
        page.RowAction.Type('d');
        page.RowAction.Type('o');
        Assert.Equal("done", page.RowAction.Picked?.Value);
        Assert.Single(page.RowAction.Choices);

        page.RowAction.Backspace();
        page.RowAction.Backspace();
        Assert.Equal(ProjectStateChoice.All.Count, page.RowAction.Choices.Count);

        Assert.True(page.EscapeAction());
        Assert.False(page.RowAction.IsOpen);
        Assert.Empty(_f.Server.ProjectWrites);
        Assert.Contains(focused, e => e.Target == ProjectFocus.Card && string.Equals(e.CardId, Kitchen, StringComparison.Ordinal));
    }

    [Fact]
    public async Task S_on_a_focused_Linear_owned_row_says_Linear_owns_state_and_Esc_closes_to_row()
    {
        var page = await Shown();
        var focused = new List<ProjectFocusEventArgs>();
        page.FocusRequested += (_, e) => focused.Add(e);
        Assert.True(page.Select(Checkout));

        Assert.True(page.Press("S"));
        Assert.True(page.RowAction.IsOpen);
        Assert.True(page.RowAction.IsStatePicker);
        Assert.True(page.RowAction.IsLinearOwnedState);
        Assert.False(page.RowAction.CanPickState);
        Assert.Empty(page.RowAction.Choices);
        Assert.Contains("Linear", page.RowAction.Message, StringComparison.Ordinal);

        Assert.True(page.EscapeAction());
        Assert.False(page.RowAction.IsOpen);
        Assert.Empty(_f.Server.ProjectWrites);
        Assert.Contains(focused, e => e.Target == ProjectFocus.Card && string.Equals(e.CardId, Checkout, StringComparison.Ordinal));
    }

    [Fact]
    public async Task H_on_a_focused_led_row_opens_confirm_without_hiding_and_Esc_cancels_to_row()
    {
        var page = await Shown();
        var focused = new List<ProjectFocusEventArgs>();
        page.FocusRequested += (_, e) => focused.Add(e);
        Assert.True(page.Select(Checkout));

        Assert.True(page.Press("H"));
        Assert.True(page.RowAction.IsOpen);
        Assert.True(page.RowAction.IsConfirmingHide);
        Assert.Equal("Hide Checkout rewrite?", page.RowAction.Heading);
        Assert.Empty(_f.Server.ProjectWrites);

        Assert.True(page.EscapeAction());
        Assert.False(page.RowAction.IsOpen);
        Assert.Empty(_f.Server.ProjectWrites);
        Assert.Contains(focused, e => e.Target == ProjectFocus.Card && string.Equals(e.CardId, Checkout, StringComparison.Ordinal));
    }

    [Fact]
    public async Task H_confirm_hides_led_row_announces_and_moves_focus_to_neighbour()
    {
        var page = await Shown();
        var spoken = new List<string>();
        var focused = new List<ProjectFocusEventArgs>();
        page.AnnouncementRequested += (_, e) => spoken.Add(e.Value);
        page.FocusRequested += (_, e) => focused.Add(e);
        Assert.True(page.Select(Checkout));
        Assert.True(page.Press("H"));

        var list = Golden("mixed");
        _ = list["projects"]!.AsArray().Remove(list["projects"]!.AsArray()[0]!);
        _f.Serve(list);

        await page.RowAction.Confirm(Token);

        Assert.False(page.RowAction.IsOpen);
        Assert.Equal((ProjectRoutes.Hide, new ProjectHide(Checkout, Hidden: true, Version: 0)), Assert.Single(_f.Server.ProjectWrites));
        Assert.Contains("Checkout rewrite hidden", spoken, StringComparer.Ordinal);
        Assert.Contains(focused, e => e.Target == ProjectFocus.Card && string.Equals(e.CardId, Mobile, StringComparison.Ordinal));
    }

    [Fact]
    public async Task H_on_a_hidden_row_confirms_unhide_and_on_attached_row_does_nothing()
    {
        var page = await Shown();
        Assert.True(page.Select(Mobile));
        Assert.False(page.Press("H"));
        Assert.False(page.RowAction.IsOpen);

        page.Hidden.Toggle();
        Assert.True(page.Select(HiddenLed));
        Assert.True(page.Press("H"));
        Assert.Equal(("Unhide Billing cleanup?", "Unhide"), (page.RowAction.Heading, page.RowAction.ConfirmText));

        await page.RowAction.Confirm(Token);

        Assert.Equal((ProjectRoutes.Hide, new ProjectHide(HiddenLed, Hidden: false, Version: 1)), Assert.Single(_f.Server.ProjectWrites));
    }

    [Fact]
    public async Task E_on_a_focused_row_requests_editing_notes()
    {
        var page = await Shown();
        var asked = new List<DeepLink>();
        page.EditNotesRequested += (_, e) => asked.Add(e.Link);

        Assert.False(page.Press("E"));
        Assert.True(page.Select(Mobile));
        Assert.True(page.Press("E"));

        Assert.Equal([page.Groups[0].Cards.Single(c => string.Equals(c.Id, Mobile, StringComparison.Ordinal)).Link], asked);
    }

    [Fact]
    public async Task Shift_O_on_a_focused_row_opens_its_first_openable_link_while_O_keeps_Sort()
    {
        var page = await Shown();
        var menus = new List<ProjectMenu>();
        page.MenuRequested += (_, e) => menus.Add(e.Menu);
        Assert.True(page.Select(Mobile));

        Assert.True(page.Press("O"));
        Assert.Equal([ProjectMenu.Sort], menus);
        Assert.Empty(_launcher.Opened);

        Assert.True(page.Press("Shift+O"));

        Assert.Equal(["https://linear.app/acme/project/5"], _launcher.Opened, StringComparer.Ordinal);
    }

    [Fact]
    public async Task Shift_O_skips_unsafe_links_and_does_nothing_without_one()
    {
        var list = Golden("mixed");
        list["projects"]![1]!["links"] = new JsonArray(new JsonObject { ["label"] = "Docs", ["url"] = "javascript:alert(1)" });
        _f.Serve(list);
        var page = await Shown();
        Assert.True(page.Select(Kitchen));

        Assert.False(page.Press("Shift+O"));
        Assert.Empty(_launcher.Opened);
    }

    [Fact]
    public async Task Delete_and_Backspace_request_remove_on_attached_or_hand_made_and_do_nothing_on_led()
    {
        var page = await Shown();
        var asked = new List<DeepLink>();
        page.RemoveRequested += (_, e) => asked.Add(e.Link);

        Assert.True(page.Select(Checkout));
        Assert.False(page.Press("Delete"));
        Assert.False(page.Press("Back"));
        Assert.Empty(asked);

        Assert.True(page.Select(Mobile));
        Assert.True(page.Press("Delete"));
        Assert.True(page.Press("Back"));
        var expected = page.Groups[0].Cards.Single(c => string.Equals(c.Id, Mobile, StringComparison.Ordinal)).Link;
        Assert.Equal([expected, expected], asked);
    }
}
