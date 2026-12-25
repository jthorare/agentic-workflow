using System.Net;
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

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private Task<ProjectsPageViewModel> Shown() => _f.Shown(Token, ProjectGrouping.None);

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
        List<ProjectPickerOption> optionsBefore = [.. page.RowAction.Options];
        Assert.Equal((true, true, true, false, "paused"), (page.RowAction.IsOpen, page.RowAction.IsStatePicker, page.RowAction.CanPickState, page.RowAction.IsLinearOwnedState, page.RowAction.Picked?.Value));

        page.RowAction.Move(-1);
        Assert.Equal("inProgress", page.RowAction.Picked?.Value);
        Assert.Equal(optionsBefore, page.RowAction.Options);
        Assert.Contains("In progress", spoken, StringComparer.Ordinal);

        await page.RowAction.Confirm(Token);

        Assert.False(page.RowAction.IsOpen);
        var (route, body) = Assert.Single(_f.Server.ProjectWrites);
        Assert.Equal((ProjectRoutes.Change(Mobile), new ProjectChange(Version: 1, State: "inProgress")), (route, body));
        Assert.Contains("Mobile app saved", spoken, StringComparer.Ordinal);
        Assert.Contains(focused, e => e.Target == ProjectFocus.Card && string.Equals(e.CardId, Mobile, StringComparison.Ordinal));
    }

    [Fact]
    public async Task S_state_picker_typing_with_space_no_matches_and_Esc_keeps_focus_on_row()
    {
        var page = await Shown();
        var spoken = new List<string>();
        var focused = new List<ProjectFocusEventArgs>();
        page.AnnouncementRequested += (_, e) => spoken.Add(e.Value);
        page.FocusRequested += (_, e) => focused.Add(e);
        Assert.True(page.Select(Kitchen));

        Assert.True(page.Press("S"));
        foreach (var key in new[] { "I", "N", "Space", "P" })
        {
            Assert.True(page.RowAction.HandleKey(key));
        }

        Assert.Equal("inProgress", page.RowAction.Picked?.Value);
        _ = Assert.Single(page.RowAction.Choices);

        Assert.True(page.RowAction.HandleKey("Z"));
        Assert.True(page.RowAction.ShowsNoMatches);
        Assert.Contains("Nothing matches", spoken, StringComparer.Ordinal);

        Assert.True(page.EscapeAction());
        Assert.False(page.RowAction.IsOpen);
        Assert.Empty(_f.Server.ProjectWrites);
        Assert.Contains(focused, e => e.Target == ProjectFocus.Card && string.Equals(e.CardId, Kitchen, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Enter")]
    [InlineData("Return")]
    public async Task HandleKey_Enter_and_Return_both_confirm_state_pick(string key)
    {
        var page = await Shown();
        Assert.True(page.Select(Mobile));
        Assert.True(page.Press("S"));
        page.RowAction.Move(-1);

        Assert.True(page.RowAction.HandleKey(key));

        Assert.False(page.RowAction.IsOpen);
        _ = Assert.Single(_f.Server.ProjectWrites);
    }

    [Fact]
    public async Task S_on_a_focused_Linear_owned_row_says_Linear_owns_state_and_Esc_closes_to_row()
    {
        var page = await Shown();
        var focused = new List<ProjectFocusEventArgs>();
        page.FocusRequested += (_, e) => focused.Add(e);
        Assert.True(page.Select(Checkout));

        Assert.True(page.Press("S"));
        Assert.Equal((true, true, true, false), (page.RowAction.IsOpen, page.RowAction.IsStatePicker, page.RowAction.IsLinearOwnedState, page.RowAction.CanPickState));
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
        Assert.Equal((true, true, "Hide Checkout rewrite?"), (page.RowAction.IsOpen, page.RowAction.IsConfirmingHide, page.RowAction.Heading));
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
    public async Task Mid_save_guards_close_pick_move_and_reopen_until_save_finishes()
    {
        _f.Server.CommandGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var page = await Shown();
        Assert.True(page.Select(Mobile));
        Assert.True(page.Press("S"));
        page.RowAction.Move(-1);

        var saving = page.RowAction.Confirm(Token);

        Assert.True(page.RowAction.IsSaving);
        page.RowAction.Close();
        page.RowAction.Move(1);
        page.RowAction.Type('d');
        Assert.True(page.RowAction.IsOpen);
        Assert.Equal("inProgress", page.RowAction.Picked?.Value);

        _f.Server.CommandGate.SetResult();
        await saving;

        Assert.Equal((false, false), (page.RowAction.IsOpen, page.RowAction.IsSaving));
    }

    [Fact]
    public async Task Stale_409_in_state_picker_refreshes_version_so_retry_succeeds()
    {
        var page = await Shown();
        Assert.True(page.Select(Mobile));
        Assert.True(page.Press("S"));
        page.RowAction.Move(-1);
        _f.Server.ProjectWriteAnswer = RouteAnswer.Problem(HttpStatusCode.Conflict, "SND-PROJECT-409", "changed");
        var fresh = JsonNode.Parse(GoldenFiles.Api("projects-id", "attached"))!.AsObject();
        fresh["project"]!["version"] = 5;
        _f.Server.ProjectAnswers[Mobile] = new RouteAnswer(HttpStatusCode.OK, fresh.ToJsonString());

        await page.RowAction.Confirm(Token);

        Assert.Equal((true, "Changed elsewhere since you opened it."), (page.RowAction.IsOpen, page.RowAction.Error));
        _f.Server.ProjectWriteAnswer = null;
        await page.RowAction.Confirm(Token);

        Assert.False(page.RowAction.IsOpen);
        Assert.Equal(5L, Assert.IsType<ProjectChange>(_f.Server.ProjectWrites[^1].Body).Version);
    }

    [Fact]
    public async Task Saving_state_to_done_that_moves_row_into_Finished_focuses_Finished_fold()
    {
        var page = await Shown();
        var focused = new List<ProjectFocusEventArgs>();
        page.FocusRequested += (_, e) => focused.Add(e);
        Assert.True(page.Select(Mobile));
        Assert.True(page.Press("S"));
        page.RowAction.Type('d');
        page.RowAction.Type('o');

        var list = Golden("mixed");
        var moved = list["projects"]!.AsArray()[2]!.DeepClone();
        moved["state"] = "done";
        _ = list["projects"]!.AsArray().Remove(list["projects"]!.AsArray()[2]!);
        list["finished"]!.AsArray().Add(moved);
        _f.Serve(list);

        await page.RowAction.Confirm(Token);

        Assert.Equal(ProjectFocus.FinishedFold, focused[^1].Target);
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
    public async Task Shift_O_opens_link_via_LinkLaunch_and_refusal_sets_FailedText_without_announcing()
    {
        var page = await Shown();
        var spoken = new List<string>();
        page.AnnouncementRequested += (_, e) => spoken.Add(e.Value);
        Assert.True(page.Select(Mobile));

        _f.Launcher.Refuse = true;
        Assert.True(page.Press("Shift+O"));
        Assert.True(page.LinkLaunch.Failed);
        Assert.Contains("linear.app/acme/project/5", page.LinkLaunch.FailedText, StringComparison.Ordinal);
        Assert.Empty(spoken);

        _f.Launcher.Refuse = false;
        Assert.True(page.Press("Shift+O"));
        Assert.False(page.LinkLaunch.Failed);
        Assert.Equal(["https://linear.app/acme/project/5"], _f.Launcher.Opened, StringComparer.Ordinal);
        Assert.Contains("Opened link for Mobile app", spoken, StringComparer.Ordinal);
    }

    [Fact]
    public async Task Unknown_origin_is_not_treated_as_owned_or_editable_and_cancelled_is_finished()
    {
        var list = Golden("mixed");
        list["projects"]![1]!["origin"] = "unknownOrigin";
        _f.Serve(list);
        var page = await Shown();
        Assert.True(page.Select(Kitchen));

        Assert.True(page.Press("S"));
        Assert.False(page.RowAction.CanPickState);
        Assert.True(page.EscapeAction());
        Assert.False(page.Press("H"));
        Assert.False(page.Press("E"));
        Assert.False(page.Press("Delete"));
        Assert.True(ProjectCapabilities.IsFinished("cancelled"));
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

    [Fact]
    public async Task Enter_on_the_state_the_picker_opened_with_closes_without_a_write()
    {
        var page = await Shown();
        Assert.True(page.Select(Mobile));
        Assert.True(page.Press("S"));

        await page.RowAction.Confirm(Token);

        Assert.False(page.RowAction.IsOpen);
        Assert.Empty(_f.Server.ProjectWrites);
    }

    [Fact]
    public async Task A_project_with_no_known_state_opens_with_nothing_picked()
    {
        var list = Golden("mixed");
        var mobile = list["projects"]!.AsArray().Single(p => string.Equals((string?)p!["id"], Mobile, StringComparison.Ordinal))!;   // why: the golden holds it
        mobile["state"] = null;
        _f.Serve(list);
        var page = await Shown();
        Assert.True(page.Select(Mobile));
        Assert.True(page.Press("S"));

        await page.RowAction.Confirm(Token);

        Assert.True(page.RowAction.IsOpen);
        Assert.Null(page.RowAction.Picked);
        Assert.Empty(_f.Server.ProjectWrites);
    }
}
