using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Start;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Start;

/// <summary>The form that starts an agent: what it shows for each answer, and that one tap is never two agents.</summary>
[Lane(TestLane.Unit)]
public sealed class StartFormTests
{
    private readonly List<StartAgentRequest> _sent = [];
    private readonly List<(string Session, bool OnScreen)> _started = [];
    private KeptPrompt _kept = KeptPrompt.InMemory();
    private int _ids;
    private Result<AgentLastStartView> _read = Choices();
    private TaskCompletionSource<Result<AgentLastStartView>>? _reading;   // set to hold the next read open
    private TaskCompletionSource<Result<AgentStartedView>> _answer = new();
    private TaskCompletionSource _slow = new();
    private TimeProvider _clock = new StillClock();

    private static AgentLastStartView Choices(string? repo = "web", string? agent = "codex") => new(
        repo,
        agent,
        [new("api", Onboarded: true), new("web", Onboarded: false)],
        [
            new("claude-code", "Claude Code", Installed: true, SignedIn: true),
            new("codex", "Codex", Installed: true, SignedIn: true, "codex login"),
            new("antigravity", "Antigravity", Installed: false, SignedIn: false),
        ]);

    private StartViewModel Form()
    {
        var form = new StartViewModel(new StartPorts(
            "studio-mac",
            _ => _reading?.Task ?? Task.FromResult(_read),
            request =>
            {
                _sent.Add(request);
                return _answer.Task;
            },
            () => "actid000" + (++_ids).ToString(System.Globalization.CultureInfo.InvariantCulture),
            _kept,
            () => _slow.Task,
            _clock,
            (session, onScreen) => _started.Add((session, onScreen))));
        _ = form.Opened();
        form.Reload.Execute(parameter: null);
        return form;
    }

    private static Result<AgentStartedView> Ok(string actId) => new AgentStartedView("sindri-" + actId, actId, "starting");

    private static Error No(string code) => new ErrorDefinition(code, ErrorKind.Unavailable, "no").With("the reason");

    private static string On(IReadOnlyList<StartChoice> choices) => Assert.Single(choices, static c => c.IsOn).Label;

    [Fact]
    public void Nothing_is_sent_when_the_phone_can_t_keep_the_start()
    {
        _kept = _kept with { Keep = static _ => throw new IOException("the disk is full") };
        var form = Form();

        form.Go.Execute(parameter: null);

        Assert.Empty(_sent);
        Assert.Equal(StartWords.NotKept, form.Status);
        Assert.True(form.CanStart);
    }

    [Fact]
    public void The_last_starts_repo_and_agent_are_picked()
    {
        var form = Form();

        Assert.Equal(("web", "Codex"), (On(form.Repos), On(form.Agents)));
        Assert.True(form.CanStart);
        Assert.Equal("Start", form.ButtonLabel);
        Assert.Equal("Starts on studio-mac, without permission prompts", form.Where);
    }

    [Fact]
    public void A_tap_on_a_row_opens_its_list_alone_and_a_pick_closes_it()
    {
        var form = Form();

        form.Rows[0].Toggle.Execute(parameter: null);
        form.Rows[1].Toggle.Execute(parameter: null);
        Assert.Equal([false, true], form.Rows.Select(static r => r.IsOpen));
        form.Agents[0].Open.Execute(parameter: null);

        Assert.Equal([false, false], form.Rows.Select(static r => r.IsOpen));
        Assert.Equal(["web", "Claude Code"], form.Rows.Select(static r => r.Value), StringComparer.Ordinal);
    }

    [Fact]
    public void A_start_sends_what_is_on_the_form_and_an_empty_prompt_as_none()
    {
        var form = Form();
        form.Repos[0].Open.Execute(parameter: null);
        (form.Prompt, form.Worktree) = ("  ", true);

        form.Go.Execute(parameter: null);

        Assert.Equal(new StartAgentRequest("api", "codex", Prompt: null, Worktree: true, "actid0001"), Assert.Single(_sent));
    }

    [Fact]
    public void A_second_tap_before_the_answer_starts_nothing()
    {
        var form = Form();

        form.Go.Execute(parameter: null);
        form.Go.Execute(parameter: null);

        _ = Assert.Single(_sent);
        Assert.False(form.CanStart);
        Assert.False(form.CanEdit);
        Assert.Equal("Starting...", form.Status);
    }

    [Fact]
    public void A_start_with_a_worktree_says_that_it_makes_one()
    {
        var form = Form();
        form.Worktree = true;

        form.Go.Execute(parameter: null);

        Assert.Equal("Making the worktree...", form.Status);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_started_agent_is_told_by_its_session_name_and_the_prompt_is_forgotten(bool stays)
    {
        var form = Form();
        form.Prompt = "fix it";
        form.Go.Execute(parameter: null);
        if (!stays)
        {
            form.Dispose();   // Back
        }

        _answer.SetResult(Ok("actid0001"));

        Assert.Equal(("sindri-actid0001", stays), Assert.Single(_started));
        Assert.Equal((string.Empty, string.Empty), (form.Prompt, _kept.Read()));
        Assert.Null(form.Status);
        _answer = new();
        form.Go.Execute(parameter: null);
        Assert.Equal("actid0002", _sent[1].ActId);
    }

    [Fact]
    public void An_answer_that_never_came_locks_the_form_and_check_again_sends_the_same_start()
    {
        var form = Form();
        form.Prompt = "fix it";
        form.Go.Execute(parameter: null);
        _answer.SetResult(No("SND-UI-002"));

        Assert.Equal(("Not sure it started.", "Check again"), (form.Status, form.ButtonLabel));
        Assert.False(form.CanEdit);
        Assert.True(form.CanStart);
        form.Repos[0].Open.Execute(parameter: null);
        _read = Choices("api", "claude-code");
        form.Reload.Execute(parameter: null);
        _answer = new();
        form.Go.Execute(parameter: null);

        Assert.Equal(_sent[0], _sent[1]);
        _answer.SetResult(Ok("actid0001"));
        Assert.True(form.CanEdit);
        Assert.Equal("Start", form.ButtonLabel);
    }

    [Theory]
    [InlineData("SND-AGENT-012", "The computer no longer has that repo. Pick another one.")]
    [InlineData("SND-AGENT-013", "Codex isn't ready on the computer. Sign in there, then start again.")]
    [InlineData("SND-AGENT-014", "The computer couldn't start it. Look at Sindri on the computer, then try again.")]
    [InlineData("SND-AGENT-017", "The prompt is longer than 8,000 characters. Shorten it.")]
    [InlineData("SND-AUTH-002", "Update Sindri on the computer to start agents from here.")]
    [InlineData("SND-SINDRI-001", "The computer didn't start it: the reason")]
    public void A_refusal_says_why_in_plain_words_and_keeps_the_text(string code, string words)
    {
        var form = Form();
        form.Prompt = "fix it";
        form.Go.Execute(parameter: null);

        _answer.SetResult(No(code));

        Assert.Equal(words, form.Status);
        Assert.True(form.IsRefused);
        Assert.Equal("fix it", form.Prompt);
        Assert.True(form.CanEdit);
        Assert.Empty(_started);
    }

    [Theory]
    [InlineData("the worktree was not made within 60 s", "The computer couldn't make the worktree in 60 seconds. Try again, or turn Worktree off.")]
    [InlineData("the worktree could not be made: made-up git line", "The computer couldn't make the worktree. Check the repo there, or turn Worktree off.")]
    [InlineData("tmux is installed, but it did not answer in time.", "The computer couldn't start it. Check tmux there, then try again.")]
    [InlineData("the session could not be started; see Sindri on the computer", "The computer couldn't start it. Look at Sindri on the computer, then try again.")]
    [InlineData("", "The computer couldn't start it. Look at Sindri on the computer, then try again.")]
    public void A_start_that_failed_names_the_next_step_for_its_reason(string reason, string words)
    {
        var form = Form();
        form.Go.Execute(parameter: null);

        _answer.SetResult(new Error("SND-AGENT-014", ErrorKind.Unavailable, reason));

        Assert.Equal(words, form.Status);
    }

    // why: a Sindri from before the start route refuses it to a phone like any route it doesn't list
    [Fact]
    public void An_older_Sindri_that_refuses_the_lists_asks_for_an_update()
    {
        _read = No("SND-AUTH-002");

        var form = Form();

        Assert.Equal("Update Sindri on the computer to start agents from here.", form.NoForm);
        Assert.False(form.HasStart);
        Assert.True(form.Unread);
    }

    [Fact]
    public void An_older_Sindri_is_named_and_nothing_can_be_started()
    {
        _read = new AgentLastStartView("api", "codex");

        var form = Form();

        Assert.Equal("Update Sindri on the computer to start agents from here.", form.NoForm);
        Assert.False(form.HasStart);
        Assert.False(form.CanStart);
    }

    [Fact]
    public void A_computer_that_names_no_repo_says_that_it_may_not_have_read_them_and_reads_again()
    {
        _read = Choices() with { Repos = [] };

        var form = Form();

        Assert.Equal("The computer named no repo. Either none is added there yet, or Sindri couldn't read them.", form.NoForm);
        Assert.False(form.HasStart);
        Assert.True(form.Unread);
        _read = Choices();
        form.Reload.Execute(parameter: null);
        Assert.Null(form.NoForm);
        Assert.False(form.Unread);
    }

    [Fact]
    public void Reading_an_empty_repo_list_again_says_that_it_reads()
    {
        _read = Choices() with { Repos = [] };
        var form = Form();
        var none = form.NoForm;
        _reading = new();

        form.Reload.Execute(parameter: null);

        Assert.Equal(("Reading what the computer can start...", false), (form.NoForm, form.Unread));
        _reading.SetResult(No("SND-UI-002"));
        Assert.Equal(("Couldn't read what the computer can start: the reason", true), (form.NoForm, form.Unread));
        Assert.NotEqual(none, form.NoForm);
    }

    [Fact]
    public void A_read_again_that_fails_says_so_over_what_was_read_before()
    {
        var form = Form();
        _read = No("SND-UI-002");

        form.Reload.Execute(parameter: null);

        Assert.Equal(("Couldn't read what the computer can start: the reason", true), (form.NoForm, form.Unread));
        Assert.True(form.HasChoices);
        Assert.True(form.CanStart);   // no link was lost in between
    }

    [Fact]
    public void An_open_form_hears_that_the_link_dropped_and_reads_again_when_it_is_back()
    {
        var form = Form();
        Action<PhonePage>? show = null;
        var home = new HomeViewModel(
            new Computer(ComputerId.Create("studio").Value, "studio-mac", "studio-mac.local", "dev"),
            static () => Task.CompletedTask,
            static () => { },
            open =>
            {
                show = open;
                return [];
            });
        home.Follow(LinkState.Connected(7415));
        show!(new PhonePage("Start", form, static () => new object()));
        _read = No("SND-UI-002");

        home.Follow(LinkState.Idle);
        Assert.False(form.CanStart);
        home.Follow(LinkState.Connected(7415));

        Assert.False(form.CanStart);
        Assert.True(form.Unread);
    }

    [Fact]
    public void After_a_lost_link_there_is_no_start_until_the_lists_were_read_again()
    {
        var form = Form();
        form.Prompt = "fix the login";
        Assert.True(form.CanStart);
        _read = No("SND-UI-002");

        ((IPhoneTab)form).LinkLost();
        Assert.False(form.CanStart);
        ((IPhoneTab)form).Shown(on: true);

        Assert.False(form.CanStart);
        Assert.Equal(("Couldn't read what the computer can start: the reason", true), (form.NoForm, form.Unread));
        Assert.Equal("fix the login", form.Prompt);

        _read = Choices();
        form.Reload.Execute(parameter: null);
        Assert.True(form.CanStart);
        Assert.Null(form.NoForm);
    }

    [Fact]
    public void A_repo_that_is_not_onboarded_has_a_note_and_still_starts()
    {
        var form = Form();

        Assert.Equal("Sindri hasn't finished setting up this repo. You can still start.", form.RepoNote);
        Assert.True(form.CanStart);
    }

    [Fact]
    public void An_agent_that_is_not_ready_says_so_before_a_tap_with_the_command_to_run()
    {
        _read = Choices() with { Agents = [new("claude-code", "Claude Code", Installed: true, SignedIn: true), new("codex", "Codex", Installed: true, SignedIn: false, "codex login")] };

        var form = Form();

        Assert.Equal("Codex", On(form.Agents));
        Assert.Equal("Not signed in on the computer", form.Agents[1].Reason);
        Assert.Equal(("Codex isn't signed in on the computer.", "codex login"), (form.AgentNote, form.Command));
        Assert.False(form.CanStart);
        form.Agents[0].Open.Execute(parameter: null);
        Assert.Null(form.AgentNote);
        Assert.True(form.CanStart);
    }

    [Fact]
    public void An_agent_that_is_not_installed_says_so()
    {
        var form = Form();

        form.Agents[2].Open.Execute(parameter: null);

        Assert.Equal("Antigravity isn't installed on the computer.", form.AgentNote);
        Assert.False(form.CanStart);
    }

    [Fact]
    public void A_read_that_fails_says_so_and_can_be_tried_again()
    {
        _read = No("SND-UI-002");
        var form = Form();
        Assert.Equal("Couldn't read what the computer can start: the reason", form.NoForm);
        Assert.True(form.Unread);

        _read = Choices();
        form.Reload.Execute(parameter: null);

        Assert.Null(form.NoForm);
        Assert.False(form.Unread);
    }

    [Fact]
    public void A_new_form_over_a_start_without_an_answer_checks_that_start_again()
    {
        var old = Form();
        (old.Prompt, old.Worktree) = ("fix it", true);
        old.Go.Execute(parameter: null);
        var first = _answer;
        _answer = new();

        var form = Form();   // another computer and back, or the app was ended

        Assert.Equal(("Not sure it started.", "Check again", "fix it"), (form.Status, form.ButtonLabel, form.Prompt));
        Assert.False(form.CanEdit);
        form.Go.Execute(parameter: null);
        Assert.Equal(_sent[0], _sent[1]);

        _answer.SetResult(Ok("actid0001"));
        form.Prompt = "the next one";
        first.SetResult(Ok("actid0001"));
        Assert.Equal("the next one", _kept.Read());
        Assert.Null(_kept.Sent());
    }

    [Theory]
    [InlineData("PHONE-KEY-UNREAD")]
    [InlineData("SND-AUTH-002")]
    public void A_check_whose_refusal_says_nothing_about_the_first_start_stays_locked(string code)
    {
        var form = Form();
        form.Prompt = "fix it";
        form.Go.Execute(parameter: null);
        _answer.SetResult(No("SND-UI-002"));
        _answer = new();
        form.Go.Execute(parameter: null);

        _answer.SetResult(No(code));

        Assert.StartsWith("Not sure it started.", form.Status, StringComparison.Ordinal);
        Assert.False(form.CanEdit);
        _answer = new();
        form.Go.Execute(parameter: null);
        Assert.Equal(_sent[0], _sent[2]);
    }

    // why: after Sindri restarted mid-start it answers 014 for the session name that its first try left running; 012 and 013 are checks it makes before it looks
    [Theory]
    [InlineData("SND-AGENT-012", "Not sure it started. The computer no longer has that repo. Look on the computer before you forget this start.")]
    [InlineData("SND-AGENT-013", "Not sure it started. Codex isn't ready. Look on the computer before you forget this start.")]
    [InlineData("SND-AGENT-014", "Not sure it started. It may be running already: look on the computer before you forget this start.")]
    public void A_check_that_the_computer_refuses_stays_locked_until_the_start_is_forgotten(string code, string words)
    {
        var form = Form();
        form.Go.Execute(parameter: null);
        _answer.SetResult(No("SND-UI-002"));
        _answer = new();
        form.Go.Execute(parameter: null);

        _answer.SetResult(No(code));

        Assert.Equal(words, form.Status);
        Assert.False(form.CanEdit);
        Assert.True(form.CanForget);
        Assert.NotNull(_kept.Sent());
    }

    [Fact]
    public void A_check_that_says_the_agent_has_ended_leaves_only_Forget_this_start()
    {
        var form = Form();
        form.Prompt = "fix it";
        form.Go.Execute(parameter: null);
        _answer.SetResult(No("SND-UI-002"));
        _answer = new();
        form.Go.Execute(parameter: null);

        _answer.SetResult(No("SND-AGENT-021"));

        Assert.Equal("The agent this start made has ended, so nothing new was started. Forget this start to start a new agent.", form.Status);
        Assert.False(form.HasStart);   // the same key gets the same answer each time
        Assert.False(form.CanStart);
        Assert.False(form.CanEdit);
        Assert.Null(form.SentNote);   // it says that the agent may be running
        Assert.True(form.CanForget);
        form.Go.Execute(parameter: null);
        Assert.Equal(2, _sent.Count);

        form.Forget.Execute(parameter: null);

        Assert.Equal((true, true, "Start", "fix it"), (form.HasStart, form.CanStart, form.ButtonLabel, form.Prompt));
        Assert.Null(form.Status);
    }

    [Fact]
    public void A_start_without_an_answer_after_a_while_may_still_be_starting_and_can_be_checked()
    {
        var form = Form();
        form.Go.Execute(parameter: null);
        var first = _answer;

        _slow.SetResult();

        Assert.Equal(("It may still be starting.", "Check again"), (form.Status, form.ButtonLabel));
        Assert.True(form.CanStart);
        Assert.False(form.CanEdit);
        (_slow, _answer) = (new(), new());
        form.Go.Execute(parameter: null);
        Assert.Equal(_sent[0], _sent[1]);
        first.SetResult(Ok("actid0001"));
        Assert.True(form.CanEdit);
        _answer.SetResult(Ok("actid0001"));
        _ = Assert.Single(_started);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_picked_repo_that_is_gone_stays_unpicked(bool byHand)
    {
        var form = Form();
        if (byHand)
        {
            form.Repos[1].Open.Execute(parameter: null);
        }

        _read = Choices() with { Repos = [new("api", Onboarded: true)] };
        form.Reload.Execute(parameter: null);
        form.Reload.Execute(parameter: null);

        Assert.DoesNotContain(form.Repos, static r => r.IsOn);
        Assert.Equal("The repo web is gone from the computer. Pick another one.", form.RepoNote);
        Assert.False(form.CanStart);
        form.Repos[0].Open.Execute(parameter: null);
        Assert.True(form.CanStart);
    }

    [Fact]
    public void A_read_still_running_when_the_link_is_back_is_followed_by_one_more()
    {
        var form = Form();
        var old = _reading = new();
        form.Reload.Execute(parameter: null);
        ((IPhoneTab)form).LinkLost();
        _reading = null;
        ((IPhoneTab)form).Shown(on: true);

        old.SetResult(No("SND-UI-002"));

        Assert.True(form.CanStart);
        Assert.Null(form.NoForm);
    }

    [Fact]
    public void A_form_whose_first_read_was_cut_reads_again_when_the_link_is_back()
    {
        var first = _reading = new();
        var form = Form();
        ((IPhoneTab)form).LinkLost();
        _reading = null;
        first.SetResult(No("SND-UI-002"));

        ((IPhoneTab)form).Shown(on: true);

        Assert.True(form.CanStart);
        Assert.Null(form.NoForm);
    }

    [Fact]
    public void After_a_lost_link_the_form_says_why_there_is_no_start()
    {
        var form = Form();
        var told = new List<string?>();
        form.PropertyChanged += (_, e) => told.Add(e.PropertyName);

        ((IPhoneTab)form).LinkLost();

        Assert.Equal("Reading what the computer can start...", form.NoForm);
        Assert.Contains(nameof(StartViewModel.NoForm), told);
    }

    [Fact]
    public void A_link_that_gave_up_takes_the_line_that_promised_a_read()
    {
        var form = Form();
        var told = new List<string?>();
        ((IPhoneTab)form).LinkLost();
        form.PropertyChanged += (_, e) => told.Add(e.PropertyName);

        ((IPhoneTab)form).LinkGaveUp();

        Assert.Null(form.NoForm);
        Assert.Contains(nameof(StartViewModel.NoForm), told);
        Assert.False(form.CanStart);
    }

    [Fact]
    public void A_form_that_heard_only_of_the_give_up_reads_when_the_link_is_back_and_says_so()
    {
        var first = _reading = new();
        var form = Form();
        ((IPhoneTab)form).LinkGaveUp();
        Assert.Null(form.NoForm);

        ((IPhoneTab)form).Shown(on: true);

        Assert.Equal("Reading what the computer can start...", form.NoForm);
        _reading = null;
        first.SetResult(No("SND-UI-002"));
        Assert.Null(form.NoForm);
        Assert.True(form.CanStart);
    }

    [Fact]
    public void The_first_read_shows_its_line_and_Start_off()
    {
        var form = new StartViewModel(new StartPorts(
            "studio-mac",
            static _ => new TaskCompletionSource<Result<AgentLastStartView>>().Task,
            _ => _answer.Task,
            static () => "actid0001",
            _kept,
            () => _slow.Task,
            new StillClock(),
            static (_, _) => { }));

        form.Reload.Execute(parameter: null);

        Assert.Equal("Reading what the computer can start...", form.NoForm);
        Assert.True(form.HasStart);
        Assert.False(form.CanStart);
    }

    [Fact]
    public void The_time_limit_of_the_call_leaves_the_line_that_it_may_still_be_starting()
    {
        var form = Form();
        form.Go.Execute(parameter: null);
        _slow.SetResult();

        _answer.SetResult(SindriUiErrors.Unreachable.With(SindriUiErrors.DeadlineMessage("127.0.0.1:5000", 120)));

        Assert.Equal(("It may still be starting.", "Check again"), (form.Status, form.ButtonLabel));
    }

    [Fact]
    public void A_start_that_was_settled_does_not_come_back_when_a_check_hangs()
    {
        var form = Form();
        form.Go.Execute(parameter: null);
        _slow.SetResult();
        var (first, slow) = (_answer, _slow = new());
        _answer = new();
        form.Go.Execute(parameter: null);

        first.SetResult(Ok("actid0001"));
        slow.SetResult();

        Assert.False(form.IsUnsure);
        Assert.Null(form.Status);
        Assert.Null(_kept.Sent());
    }

    [Fact]
    public void A_kept_start_says_when_it_was_sent_and_can_be_forgotten()
    {
        _clock = new TwoHoursEast();   // the phone's own time zone, whatever this computer's is
        var old = Form();
        old.Prompt = "fix it";
        old.Go.Execute(parameter: null);
        var first = _answer;
        _answer = new();
        var form = Form();
        Assert.Equal("Sent Jan 1, 11:30. The agent may be running already.", form.SentNote);

        form.Forget.Execute(parameter: null);

        Assert.Equal((false, "Start", "fix it"), (form.IsUnsure, form.ButtonLabel, form.Prompt));
        Assert.Null(form.SentNote);
        Assert.Null(_kept.Sent());
        Assert.True(form.CanStart);
        first.SetResult(Ok("actid0001"));
        Assert.Equal("fix it", form.Prompt);
        form.Go.Execute(parameter: null);
        Assert.NotEqual(_sent[0].ActId, _sent[^1].ActId, StringComparer.Ordinal);
    }

    [Fact]
    public void The_typed_prompt_is_kept_and_comes_back()
    {
        Form().Prompt = "half typed";

        Assert.Equal("half typed", Form().Prompt);
    }

    private sealed class TwoHoursEast : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone { get; } = TimeZoneInfo.CreateCustomTimeZone("east", TimeSpan.FromHours(2), "east", "east");

        public override DateTimeOffset GetUtcNow() => new(2026, 1, 1, 9, 30, 0, TimeSpan.Zero);
    }
}
