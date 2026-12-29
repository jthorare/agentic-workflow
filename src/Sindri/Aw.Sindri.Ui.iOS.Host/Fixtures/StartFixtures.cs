using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Start;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.iOS.Host.Fixtures;

/// <summary>The form that starts an agent, in each state, with made-up repos and agents.</summary>
internal static class StartFixtures
{
    private const string Words = "Add a retry to the order export when the bucket is slow, with a test.";

    private static readonly TaskCompletionSource<Result<AgentStartedView>> _never = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static readonly AgentLastStartView _choices = new(
        "shop-api",
        "claude-code",
        [new("shop-api", Onboarded: true), new("shop-web", Onboarded: true), new("billing-reports-and-exports", Onboarded: false)],
        [
            new("claude-code", "Claude Code", Installed: true, SignedIn: true),
            new("codex", "Codex", Installed: true, SignedIn: false, "codex login"),
            new("antigravity", "Antigravity", Installed: false, SignedIn: false),
        ]);

    /// <summary>Adds the form's screens to the others.</summary>
    /// <param name="over">Puts a page over the Wall.</param>
    /// <param name="screens">The other screens.</param>
    /// <returns>All of them.</returns>
    internal static Dictionary<string, Func<object>> Screens(Func<PhonePage, HomeViewModel> over, Dictionary<string, Func<object>> screens)
    {
        void Add(string name, Func<StartViewModel> form) => screens.Add(name, () => over(new PhonePage(StartWords.Title, form(), static () => new StartView()) { Closes = true }));

        Add("9-start", static () => Form(_choices));
        Add("9m-start-unread", static () => Form(choices: null));
        Add("9n-start-kept", static () => Form(_choices, kept: true));
        Add("9k-start-empty", static () => Form(_choices, words: string.Empty));
        Add("9l-start-still-starting", static () => Tapped(worktree: true, static () => _never.Task, slow: true));
        Add("9b-start-not-signed-in", static () => Picked(Form(_choices), agent: 1));
        Add("9c-start-not-onboarded", static () => Picked(Form(_choices), repo: 2));
        Add("9d-start-no-repo", static () => Form(_choices with { Repos = [] }));
        Add("9e-start-older-sindri", static () => Form(new AgentLastStartView(Repo: null, Agent: null)));
        Add("9f-start-making-worktree", static () => Tapped(worktree: true, static () => _never.Task));
        Add("9g-start-not-sure", static () => Tapped(worktree: false, static () => Failed("SND-UI-002")));
        Add("9i-start-agents", static () => Listed(Form(_choices), row: 1));
        Add("9j-start-repos", static () => Listed(Form(_choices), row: 0));
        Add("9h-start-refused", static () => Tapped(worktree: false, static () => Failed("SND-AGENT-014")));
        Add("9o-start-update", static () => Older());
        return screens;
    }

    private static StartViewModel Form(
        AgentLastStartView? choices, Func<Task<Result<AgentStartedView>>>? send = null, string words = Words, bool slow = false, bool kept = false)
    {
        var place = KeptPrompt.InMemory();
        place.Write(words);
        if (kept)
        {
            place.Keep(new SentStart(new StartAgentRequest("shop-api", "claude-code", words, Worktree: false, "0123456789abcdef"), new DateTimeOffset(2026, 1, 12, 14, 5, 0, TimeSpan.Zero)));
        }

        var form = new StartViewModel(new StartPorts(
            "studio-mac", _ => Read(choices), _ => (send ?? (static () => Failed("SND-UI-002")))(), static () => "0123456789abcdef", place,
            () => slow ? Task.CompletedTask : _never.Task, new StillClock(), static (_, _) => { }));
        form.Reload.Execute(parameter: null);
        return form;
    }

    // a Sindri from before the start route refuses it to a phone
    private static StartViewModel Older()
    {
        var form = new StartViewModel(new StartPorts(
            "studio-mac", static _ => Task.FromResult<Result<AgentLastStartView>>(new Error("SND-AUTH-002", ErrorKind.Forbidden, "made up")),
            static _ => Failed("SND-UI-002"), static () => "0123456789abcdef", KeptPrompt.InMemory(), static () => _never.Task, new StillClock(), static (_, _) => { }));
        form.Reload.Execute(parameter: null);
        return form;
    }

    // no choices: the computer didn't answer
    private static Task<Result<AgentLastStartView>> Read(AgentLastStartView? choices) => Task.FromResult(
        choices is null ? (Result<AgentLastStartView>)SindriUiErrors.Unreachable.With("the link dropped") : choices);

    private static StartViewModel Picked(StartViewModel form, int repo = 0, int agent = 0)
    {
        form.Repos[repo].Open.Execute(parameter: null);
        form.Agents[agent].Open.Execute(parameter: null);
        return form;
    }

    private static StartViewModel Listed(StartViewModel form, int row)
    {
        form.Rows[row].Toggle.Execute(parameter: null);
        return form;
    }

    private static StartViewModel Tapped(bool worktree, Func<Task<Result<AgentStartedView>>> send, bool slow = false)
    {
        var form = Form(_choices, send, slow: slow);
        form.Worktree = worktree;
        form.Go.Execute(parameter: null);
        return form;
    }

    private static Task<Result<AgentStartedView>> Failed(string code) =>
        Task.FromResult<Result<AgentStartedView>>(new ErrorDefinition(code, ErrorKind.Unavailable, "made up").With("made up"));
}
