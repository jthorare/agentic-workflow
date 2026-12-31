using Aw.Sindri.Ui.Api.Boards;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.Views.Board;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>A column's skill, chosen with clicks on the column itself (issue 6774).</summary>
[Lane(TestLane.Integration)]
public sealed class BoardColumnSkillTests
{
    private const string Doing = "In Progress";

    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public Task A_skill_is_chosen_with_clicks_and_shows_on_the_column() => OnBoard([], async (window, hub) =>
    {
        var open = window.GetVisualDescendants().OfType<Button>()
            .First(static b => string.Equals(b.Name, "BoardColumnSkillButton", StringComparison.Ordinal) && b.DataContext is BoardColumnViewModel held && string.Equals(held.Key, Doing, StringComparison.Ordinal));

        Click(open);
        var panel = (Control)((Flyout)open.Flyout!).Content!;   // why: the button above declares its flyout with a panel in it
        var column = (BoardColumnViewModel)open.DataContext!;   // why: the button was picked by its column
        Assert.Equal(["prChampion", "review"], column.Skill.Choices.Select(static c => c.Name), StringComparer.Ordinal);
        Find<ComboBox>(panel, "ColumnSkillPicker").SelectedItem = column.Skill.Choices[0];
        Find<ComboBox>(panel, "ColumnSkillValue").SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();
        Click(Find<Button>(panel, "ColumnSkillSave"));
        await Task.Yield();
        Dispatcher.UIThread.RunJobs();

        Assert.Contains($"save-binding brd_qa|{Doing}|enter|/prChampion:pull", _server.BoardCallLog, StringComparer.Ordinal);
        Assert.Equal("/prChampion", column.Skill.Badge);
    });

    [Theory]
    [InlineData("acme/app", false, "Neither you nor this repository has a skill.")]
    [InlineData(null, false, "This board has no repository, and you have no skills of your own.")]
    [InlineData("acme/app", true, "This computer has no copy of the board's repository, and you have no skills of your own.")]
    public Task With_no_installed_skill_the_flyout_says_so(string? repo, bool noCopy, string says) => OnBoard([], async (_, hub) =>
    {
        _server.InstalledSkills = [];
        _server.SkillsRepo = repo;
        _server.SkillsNoCopy = noCopy;
        var column = Column(hub);

        await hub.OpenColumnSkillAsync(column, Token);

        Assert.Equal((says, false), (column.Skill.Note, column.Skill.CanSave));
    });

    [Fact]
    public Task A_board_without_a_repository_says_whose_skills_are_listed() => OnBoard([], async (_, hub) =>
    {
        _server.SkillsRepo = null;
        var column = Column(hub);

        await hub.OpenColumnSkillAsync(column, Token);

        Assert.Equal("This board has no repository, so only your own skills are listed.", column.Skill.Note);
    });

    [Fact]
    public Task While_the_list_is_read_and_after_it_failed_nothing_can_be_saved() => OnBoard([Rule("review")], async (_, hub) =>
    {
        var column = Column(hub);
        await hub.OpenColumnSkillAsync(column, Token);
        var answer = new TaskCompletionSource();
        _server.HoldBoardCall("column-skills brd_qa", answer.Task);
        _server.ColumnSkillsError = new Error("SND-CLI-003", ErrorKind.Invalid, "no answer");

        var opening = hub.OpenColumnSkillAsync(column, Token);

        Assert.Equal(("Loading the skills...", 0, null, false), (column.Skill.Note, column.Skill.Choices.Count, column.Skill.Chosen, column.Skill.CanSave));
        answer.SetResult();
        await opening;
        Assert.Contains("No answer", column.Skill.Note, StringComparison.Ordinal);
        Assert.Equal((0, null, false), (column.Skill.Choices.Count, column.Skill.Chosen, column.Skill.CanSave));
    });

    [Fact]
    public Task A_rule_that_holds_another_name_of_a_skill_shows_that_skill_and_keeps_the_name() => OnBoard([Rule("plug")], async (_, hub) =>
    {
        _server.InstalledSkills = ["review", "tool:plug"];
        _server.SkillAliases["tool:plug"] = ["plug"];
        var column = Column(hub);

        await hub.OpenColumnSkillAsync(column, Token);

        Assert.Equal(("tool:plug", "plug", 2), (column.Skill.Picked?.Name, column.Skill.Chosen, column.Skill.Choices.Count));
        await hub.SaveColumnSkillAsync(column, Token);
        Assert.Contains($"save-binding brd_qa|{Doing}|enter|/plug:none", _server.BoardCallLog, StringComparer.Ordinal);
    });

    [Fact]
    public Task A_refused_save_says_why() => OnBoard([], async (_, hub) =>
    {
        var column = Column(hub);
        await hub.OpenColumnSkillAsync(column, Token);
        column.Skill.Chosen = "review";
        _server.BoardWriteError = new Error("SND-CLI-003", ErrorKind.Invalid, "Claude Code loads no skill 'review' for acme/app");

        await hub.SaveColumnSkillAsync(column, Token);

        Assert.Contains("loads no skill 'review'", column.Skill.Note, StringComparison.Ordinal);
        Assert.False(column.Skill.HasBadge);
    });

    [Fact]
    public Task A_rule_set_elsewhere_is_shown_before_it_is_replaced() => OnBoard([Rule("prChampion", "review")], async (_, hub) =>
    {
        var column = Column(hub);

        await hub.OpenColumnSkillAsync(column, Token);

        Assert.Equal(("/prChampion +1", "Replace", null), (column.Skill.Badge, column.Skill.SaveText, column.Skill.Chosen));
        Assert.Contains("/prChampion, /review", column.Skill.Held, StringComparison.Ordinal);
    });

    [Fact]
    public Task Remove_takes_the_skill_off_the_column() => OnBoard([Rule("review")], async (_, hub) =>
    {
        var column = Column(hub);
        await hub.OpenColumnSkillAsync(column, Token);
        Assert.Equal(("review", "Save"), (column.Skill.Chosen, column.Skill.SaveText));

        await hub.RemoveColumnSkillAsync(column, Token);

        Assert.Contains("binding-state brd_qa|bnd_skill|active|disabled", _server.BoardCallLog, StringComparer.Ordinal);
        Assert.False(column.Skill.HasBadge);
    });

    [Fact]
    public Task A_save_switches_a_paused_rule_on() => OnBoard([Rule("review") with { Paused = true }], async (_, hub) =>
    {
        var column = Column(hub);
        Assert.Equal("/review (paused)", column.Skill.Badge);
        await hub.OpenColumnSkillAsync(column, Token);

        await hub.SaveColumnSkillAsync(column, Token);

        Assert.Contains("binding-state brd_qa|bnd_skill|active|enabled", _server.BoardCallLog, StringComparer.Ordinal);
        Assert.Equal("/review", column.Skill.Badge);
    });

    [Fact]
    public Task A_save_whose_switch_on_fails_says_the_rule_is_still_paused() => OnBoard([Rule("review") with { Paused = true }], async (_, hub) =>
    {
        var column = Column(hub);
        await hub.OpenColumnSkillAsync(column, Token);
        _server.BoardStateError = new Error("SND-CLI-003", ErrorKind.Invalid, "the rule changed");

        await hub.SaveColumnSkillAsync(column, Token);

        Assert.Contains("still paused", column.Skill.Note, StringComparison.Ordinal);
        Assert.Equal("/review (paused)", column.Skill.Badge);
    });

    [Fact]
    public Task A_save_keeps_the_rules_filter_and_says_so() => OnBoard([Rule("review") with { Filter = new BoardBindingFilterView(HasPr: true) }], async (_, hub) =>
    {
        var column = Column(hub);
        await hub.OpenColumnSkillAsync(column, Token);

        Assert.Contains("has a filter", column.Skill.Filtered, StringComparison.Ordinal);
        await hub.SaveColumnSkillAsync(column, Token);

        Assert.Equal(new BoardBindingFilterView(HasPr: true), column.Skill.Rule?.Filter);
    });

    [Fact]
    public Task A_rule_with_an_output_is_shown_before_it_is_replaced() => OnBoard([Rule("review") with { Skills = [new ColumnSkillView("review", "none", "pull")] }], async (_, hub) =>
    {
        var column = Column(hub);

        await hub.OpenColumnSkillAsync(column, Token);

        Assert.Equal("Replace", column.Skill.SaveText);
    });

    [Fact]
    public Task A_rule_with_fixed_arguments_is_shown_before_it_is_replaced() => OnBoard([Rule("review") with { Skills = [new ColumnSkillView("review", "none", Args: "--no-champion")] }], async (_, hub) =>
    {
        var column = Column(hub);

        await hub.OpenColumnSkillAsync(column, Token);

        Assert.Equal("Replace", column.Skill.SaveText);
    });

    [Fact]
    public Task Before_a_save_one_line_says_what_will_happen() => OnBoard([Rule("qa") with { Paused = true }, Bound("nightly")], async (_, hub) =>
    {
        var column = Column(hub);
        await hub.OpenColumnSkillAsync(column, Token);

        column.Skill.Chosen = "review";
        column.Skill.ValueIndex = 1;

        Assert.Equal(
            "When a card enters In Progress, its agent runs /review <pull request number>. This replaces /qa. The workflow nightly stays, so both run. This stage is paused: Save turns it on.",
            column.Skill.Preview);
    });

    [Fact]
    public Task Saving_a_workflow_on_a_column_with_a_skill_says_that_both_run() => OnBoard([Rule("review")], async (_, hub) =>
    {
        hub.DraftColumn = Doing;
        hub.DraftWorkflowSlug = "nightly";

        await hub.SaveBindingAsync(Token);

        Assert.Contains("/review stays, so both run", hub.SettingsStatus, StringComparison.Ordinal);
    });

    [Fact]
    public Task Without_a_copy_of_the_repo_the_menu_says_what_is_listed() => OnBoard([], async (_, hub) =>
    {
        _server.SkillsNoCopy = true;
        var column = Column(hub);

        await hub.OpenColumnSkillAsync(column, Token);

        Assert.Equal("This computer has no copy of the board's repository, so only your own skills are listed.", column.Skill.Note);
    });

    [Fact]
    public Task A_saved_skill_that_is_not_installed_is_marked_in_the_menu() => OnBoard([Rule("gone")], async (_, hub) =>
    {
        var column = Column(hub);

        await hub.OpenColumnSkillAsync(column, Token);

        Assert.Equal(("gone", "Not installed here."), (column.Skill.Picked?.Name, column.Skill.Picked?.Description));
    });

    [Fact]
    public Task A_deleted_skill_says_on_the_column_and_in_the_menu_that_nothing_is_sent() => OnBoard([Rule("proof") with { Paused = true }], async (_, hub) =>
    {
        var column = Column(hub);
        Assert.Equal("/proof (not installed) (paused)", column.Skill.Badge);

        await hub.OpenColumnSkillAsync(column, Token);

        Assert.Equal(
            ("proof", false, "/proof is not installed here, so a card that enters In Progress gets nothing."),
            (column.Skill.Chosen, column.Skill.CanSave, column.Skill.Preview));
        column.Skill.Chosen = "review";
        Assert.True(column.Skill.CanSave);
    });

    [Fact]
    public Task Without_a_copy_of_the_repo_no_skill_is_called_missing() => OnBoard([Rule("proof")], async (_, hub) =>
    {
        _server.SkillsNoCopy = true;
        var column = Column(hub);

        await hub.OpenColumnSkillAsync(column, Token);

        Assert.Equal(("/proof", true), (column.Skill.Badge, column.Skill.CanSave));
    });

    [Fact]
    public Task After_each_choice_with_the_keys_the_focus_stays_in_the_menu() => OnBoard([], async (window, hub) =>
    {
        var open = window.GetVisualDescendants().OfType<Button>()
            .First(static b => string.Equals(b.Name, "BoardColumnSkillButton", StringComparison.Ordinal) && b.DataContext is BoardColumnViewModel held && string.Equals(held.Key, Doing, StringComparison.Ordinal));
        Click(open);
        var panel = (Control)((Flyout)open.Flyout!).Content!;   // why: the button above declares its flyout with a panel in it
        var picker = Find<ComboBox>(panel, "ColumnSkillPicker");
        _ = picker.Focus(NavigationMethod.Tab);
        Dispatcher.UIThread.RunJobs();

        for (var choice = 0; choice < 10; choice++)
        {
            Press(Focused(panel), PhysicalKey.ArrowDown, RawInputModifiers.Alt);
            Assert.True(picker.IsDropDownOpen, "Alt+Down opens the list");
            Press(Focused(panel), choice % 2 == 0 ? PhysicalKey.ArrowDown : PhysicalKey.ArrowUp);
            Press(Focused(panel), PhysicalKey.Enter);
            await Task.Yield();
            Dispatcher.UIThread.RunJobs();
            Assert.Same(picker, Focused(panel));
        }

        Press(Focused(panel), PhysicalKey.Tab);
        Press(Focused(panel), PhysicalKey.Tab);
        Assert.Same(Find<Button>(panel, "ColumnSkillSave"), Focused(panel));
        Press(Focused(panel), PhysicalKey.Escape);
        Assert.False(open.Flyout!.IsOpen);
    });

    private static Control Focused(Control within) => (Control)TopLevel.GetTopLevel(within)!.FocusManager!.GetFocusedElement()!;   // why: the menu is open, so something holds the focus

    private static void Press(Control at, PhysicalKey key, RawInputModifiers held = RawInputModifiers.None)
    {
        var top = TopLevel.GetTopLevel(at)!;   // why: a focused control is on screen
        top.KeyPressQwerty(key, held);
        top.KeyReleaseQwerty(key, held);
        Dispatcher.UIThread.RunJobs();
    }

    private static BoardBindingRowView Bound(string workflow) => Rule("x") with { Id = "bnd_workflow", Skills = null, Workflow = workflow };

    private static BoardColumnViewModel Column(BoardHubViewModel hub) => hub.Columns.Single(static c => string.Equals(c.Key, Doing, StringComparison.Ordinal));

    private static BoardBindingRowView Rule(params string[] skills) => new(
        "bnd_skill", "brd_qa", Doing, "enter", ActionName: null, Filter: null, Workflow: null, WorkflowRevision: 0, SpecHash: null,
        Repo: "acme/app", InputMap: null, OutcomeDestination: null, Paused: false, Disabled: false, Revision: 1, BoardSamples.Noon,
        [.. skills.Select(static s => new ColumnSkillView(s, "none"))]);

    private static T Find<T>(Control root, string name)
        where T : Control => root.GetVisualDescendants().OfType<T>().First(c => string.Equals(c.Name, name, StringComparison.Ordinal));

    private static void Click(Control target)
    {
        var top = TopLevel.GetTopLevel(target)!;   // why: a control on screen has a top level
        var at = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), top)!.Value;   // why: both are in one tree
        top.MouseDown(at, MouseButton.Left);
        top.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private async Task OnBoard(BoardBindingRowView[] rules, Func<Window, BoardHubViewModel, Task> body) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardColumnSkillTests).Assembly).Dispatch(async () =>
        {
            _server.SeedBoards(new ComposedBoardView(
                new BoardRowView("brd_qa", "Board", ["To Do", Doing, "Done"], "acme/app"), [], [], LeftBehind: 0, BoardSamples.Github));
            _server.SeedBoardBindings("brd_qa", rules);
            using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), clock: new FakeTimeProvider(BoardSamples.Noon));
            await hub.Refresh(_url, Token);
            var window = new Window { Content = new BoardView { DataContext = hub }, Width = 1400, Height = 800 };
            try
            {
                window.Show();
                Dispatcher.UIThread.RunJobs();
                await body(window, hub);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);
}
