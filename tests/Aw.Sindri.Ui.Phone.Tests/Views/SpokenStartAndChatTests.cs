using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.SessionPage;
using Aw.Sindri.Ui.Phone.Start;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>What VoiceOver says of the form that starts an agent, and of the chat with an agent.</summary>
[Trait("Lane", "integration")]
public sealed class SpokenStartAndChatTests
{
    private const string OwnWorktree = "Own worktree";

    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly List<string> _said = [];

    [Theory]
    [InlineData("9-start", "Repo, shop-api, collapsed")]
    [InlineData("9-start", "Agent, Claude Code, collapsed")]
    [InlineData("9i-start-agents", "Agent, Claude Code, expanded")]
    [InlineData("9i-start-agents", "Repo, shop-api, collapsed")]
    [InlineData("9j-start-repos", "Repo, shop-api, expanded")]
    [InlineData("9i-start-agents", "Claude Code, selected")]
    [InlineData("9i-start-agents", "Codex, Not signed in on the computer")]
    [InlineData("9j-start-repos", "shop-api, selected")]
    public Task A_row_and_a_choice_say_what_is_picked(string fixture, string expected) => OnUi(() =>
    {
        var (window, _, _) = Open(fixture);

        var names = window.GetVisualDescendants().OfType<Button>().Where(static b => b.IsEffectivelyVisible).Select(Name);

        Assert.Contains(expected, names);
        window.Close();
        return Task.CompletedTask;
    });

    // why: an open list is told by a turned arrow, which is a drawing, and iOS gets no expanded state from Avalonia
    [Fact]
    public Task A_tap_on_a_row_is_heard_to_open_and_close_its_list() => OnUi(() =>
    {
        var (window, _, home) = Open("9-start");
        var form = Assert.IsType<StartViewModel>(home.Sheet!.Model);
        var row = Assert.Single(window.GetVisualDescendants().OfType<Button>(), b => b.DataContext == form.Rows[0]);
        var peer = ControlAutomationPeer.CreatePeerForElement(row);
        var told = new List<object?>();
        peer.PropertyChanged += (_, e) => told.Add(e.NewValue);
        Assert.Equal("Repo, shop-api, collapsed", peer.GetName());

        form.Rows[0].Toggle.Execute(parameter: null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Repo, shop-api, expanded", peer.GetName());
        Assert.Contains("Repo, shop-api, expanded", told);

        told.Clear();
        form.Rows[0].Toggle.Execute(parameter: null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Repo, shop-api, collapsed", peer.GetName());
        Assert.Contains("Repo, shop-api, collapsed", told);
        window.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task The_worktree_switch_says_whether_it_is_on() => OnUi(() =>
    {
        var (window, _, home) = Open("9-start");
        var form = Assert.IsType<StartViewModel>(home.Sheet!.Model);
        var toggle = Assert.Single(window.GetVisualDescendants().OfType<ToggleSwitch>(), static t => t.IsEffectivelyVisible);
        var peer = ControlAutomationPeer.CreatePeerForElement(toggle);
        var told = new List<object?>();
        peer.PropertyChanged += (_, e) => told.Add(e.NewValue);
        Assert.Equal("Own worktree, off", peer.GetName());

        form.Worktree = true;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("Own worktree, on", peer.GetName());
        Assert.Contains("Own worktree, on", told);

        // why: the switch says these words, so the label beside it would be read twice
        var label = Assert.Single(window.GetVisualDescendants().OfType<TextBlock>(), static t => t.IsEffectivelyVisible && string.Equals(t.Text, OwnWorktree, StringComparison.Ordinal));
        Assert.False(ControlAutomationPeer.CreatePeerForElement(label).IsControlElement());
        window.Close();
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData("9-start", "New agent")]
    [InlineData("12-session-chat", "Retry the order export")]
    public Task The_title_of_a_page_is_a_heading(string fixture, string title) => OnUi(() =>
    {
        var (window, _, _) = Open(fixture);

        var shown = Assert.Single(window.GetVisualDescendants().OfType<TitleText>(), t => t.IsEffectivelyVisible && string.Equals(t.Text, title, StringComparison.Ordinal));

        Assert.Equal(AutomationControlType.Header, ControlAutomationPeer.CreatePeerForElement(shown).GetAutomationControlType());
        window.Close();
        return Task.CompletedTask;
    });

    // why: VoiceOver stays on a control, and a row that is made anew takes its place away
    [Fact]
    public Task A_tap_on_a_row_and_a_pick_keep_the_same_buttons() => OnUi(() =>
    {
        var (window, _, home) = Open("9-start");
        var form = Assert.IsType<StartViewModel>(home.Sheet!.Model);
        Button[] Buttons() => [.. window.GetVisualDescendants().OfType<Button>().Where(static b => b.DataContext is StartRow or StartChoice)];

        form.Rows[0].Toggle.Execute(parameter: null);
        Dispatcher.UIThread.RunJobs();
        var before = Buttons();
        form.Repos[1].Open.Execute(parameter: null);
        form.Reload.Execute(parameter: null);
        Dispatcher.UIThread.RunJobs();
        form.Rows[0].Toggle.Execute(parameter: null);
        Dispatcher.UIThread.RunJobs();

        var after = Buttons();
        Assert.Equal(before.Length, after.Length);
        Assert.All(before.Zip(after), static pair => Assert.Same(pair.First, pair.Second));
        Assert.Contains(form.Repos[1].Label + ", selected", after.Select(Name));
        window.Close();
        return Task.CompletedTask;
    });

    // why: a repo that came or went must not make the other buttons anew, or VoiceOver loses its place in the open list
    [Fact]
    public Task A_read_that_adds_and_drops_a_repo_keeps_the_other_buttons_of_the_open_list() => OnUi(() =>
    {
        var read = Repos("api", "web", "ops");
        var form = Form(() => Task.FromResult(read));
        var window = Show(new StartView { DataContext = form });
        Button[] Choices() => [.. window.GetVisualDescendants().OfType<Button>().Where(static b => b.DataContext is StartChoice && b.IsEffectivelyVisible)];
        form.Repos[2].Open.Execute(parameter: null);
        form.Rows[0].Toggle.Execute(parameter: null);
        Dispatcher.UIThread.RunJobs();
        var before = Choices().ToDictionary(Name, StringComparer.Ordinal);

        read = Repos("web", "lab", "ops");
        form.Reload.Execute(parameter: null);
        Dispatcher.UIThread.RunJobs();

        var after = Choices();
        Assert.True(form.Rows[0].IsOpen);
        Assert.Equal(["web", "lab", "ops, selected"], after.Select(Name), StringComparer.Ordinal);
        Assert.Same(before["web"], after[0]);
        Assert.Same(before["ops, selected"], after[2]);
        window.Close();
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(true, 1, "Codex isn't signed in on the computer.")]
    [InlineData(false, 2, StartWords.NotOnboarded)]
    public Task A_note_on_what_was_picked_is_said(bool agent, int picked, string expected) => OnUi(() =>
    {
        var (window, view, home) = Open("9-start");
        var form = Assert.IsType<StartViewModel>(home.Sheet!.Model);
        var marks = Marks(view);

        (agent ? form.Agents : form.Repos)[picked].Open.Execute(parameter: null);
        Look(marks);

        Assert.Contains(expected, _said);
        window.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task A_second_repo_that_is_not_set_up_has_its_note_said_again_and_a_refresh_says_nothing() => OnUi(() =>
    {
        Result<AgentLastStartView> read = new AgentLastStartView(
            "api",
            "codex",
            [new("api", Onboarded: true), new("web", Onboarded: false), new("ops", Onboarded: false)],
            [new("codex", "Codex", Installed: true, SignedIn: true)]);
        var form = Form(() => Task.FromResult(read));
        var view = new StartView { DataContext = form };
        var window = Show(view);
        var marks = Marks(view);

        foreach (var repo in (int[])[1, 2, 2])
        {
            form.Repos[repo].Open.Execute(parameter: null);
            Look(marks);
        }

        form.Reload.Execute(parameter: null);
        Look(marks);

        Assert.Equal([StartWords.NotOnboarded, StartWords.NotOnboarded], _said);
        window.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task Why_there_is_nothing_to_pick_is_said_when_it_changes() => OnUi(() =>
    {
        Result<AgentLastStartView> read = Unreachable();
        var form = Form(() => Task.FromResult(read));
        var view = new StartView { DataContext = form };
        var window = Show(view);
        var marks = Marks(view);

        read = new AgentLastStartView(Repo: null, Agent: null);
        form.Reload.Execute(parameter: null);
        Look(marks);

        Assert.Equal([StartWords.Older], _said);
        window.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task A_press_of_Try_again_that_fails_the_same_way_is_said() => OnUi(async () =>
    {
        var rig = new PhoneRig();
        var form = Form(static () => Task.FromResult(Unreachable()));
        var view = new PhoneView { DataContext = rig.App };
        var window = Show(view);
        view.Cover.Content = null;
        view.Slot.Content = new StartView { DataContext = form };
        Dispatcher.UIThread.RunJobs();

        var again = Assert.Single(window.GetVisualDescendants().OfType<Button>(), static b => b.IsEffectivelyVisible && string.Equals(b.Content as string, "Try again", StringComparison.Ordinal));
        Assert.IsAssignableFrom<IInvokeProvider>(ControlAutomationPeer.CreatePeerForElement(again)).Invoke();
        for (var i = 0; !again.Command!.CanExecute(parameter: null); i++)
        {
            Assert.True(i < 4000, "the read never ended");
            await Task.Delay(TimeSpan.FromMilliseconds(1), TimeProvider.System, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
        }

        Dispatcher.UIThread.RunJobs();

        Assert.Equal([(form.NoForm!, true)], rig.System.Announced);
        window.Close();
    });

    // why: the line stands at the top of the talk, and a long chat is read at its end
    [Fact]
    public Task A_failed_read_of_a_long_chat_is_said() => OnUi(() =>
    {
        var fails = false;
        MateMessageView[] talk = [.. Enumerable.Range(1, 20).Select(i => new MateMessageView(i, "mate", KnownInstants.Epoch, "a line of the talk"))];
        var chat = new ChatTalk(
            (after, _, _) => Task.FromResult<Result<MateMessagesView>>(fails
                ? new Error("SND-CLI-001", ErrorKind.Unavailable, "not running")
                : new MateMessagesView("a", "idle", after is null ? talk : [])),
            static (_, _) => throw new NotSupportedException(),
            _clock,
            SessionWords.Subject);
        var view = new ChatView { DataContext = chat };
        var window = Show(view);
        chat.Shown(on: true);
        var marks = Marks(view);

        fails = true;
        _clock.Advance(TimeSpan.FromSeconds(6));
        Look(marks);

        Assert.Equal(["Couldn't read the chat: not running"], _said);
        chat.Shown(on: false);
        window.Close();
        return Task.CompletedTask;
    });

    private static Result<AgentLastStartView> Repos(params string[] names) => new AgentLastStartView(
        "api",
        "codex",
        [.. names.Select(static n => new StartRepoView(n, Onboarded: true))],
        [new("codex", "Codex", Installed: true, SignedIn: true)]);

    private static Result<AgentLastStartView> Unreachable() => new Error("SND-UI-002", ErrorKind.Unavailable, "no answer");

    private static StartViewModel Form(Func<Task<Result<AgentLastStartView>>> read)
    {
        var form = new StartViewModel(new StartPorts(
            "studio-mac",
            _ => read(),
            static _ => throw new NotSupportedException(),
            static () => "actid0001",
            KeptPrompt.InMemory(),
            static () => new TaskCompletionSource().Task,
            TimeProvider.System,
            static (_, _) => { }));
        form.Reload.Execute(parameter: null);
        return form;
    }

    private static string Name(Control control) => ControlAutomationPeer.CreatePeerForElement(control).GetName() ?? string.Empty;

    private static (Window Window, PhoneView View, HomeViewModel Home) Open(string fixture)
    {
        var home = Assert.IsType<HomeViewModel>(PhoneFixtures.Make(fixture));
        var view = new PhoneView();
        view.Slot.Content = home;
        return (Show(view), view, home);
    }

    private static Window Show(Control content)
    {
        var window = new Window { Width = 381, Height = 678, Content = content };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    // the page has been up for a while
    private SpokenMarks Marks(Control view)
    {
        var marks = new SpokenMarks(view, new PhoneVoice((words, _) => _said.Add(words), _clock), static () => false);
        Look(marks);
        _clock.Advance(TimeSpan.FromSeconds(2));
        return marks;
    }

    private static void Look(SpokenMarks marks)
    {
        Dispatcher.UIThread.RunJobs();
        marks.Look();
    }

    private static Task OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(SpokenStartAndChatTests).Assembly).Dispatch(
        async () =>
        {
            await body();
            return true;
        },
        TestContext.Current.CancellationToken);
}
