using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.iOS.Host.Fixtures;

/// <content>The sheet over the Mate tab, with made-up models, instructions and questions.</content>
internal static partial class MateFixtures
{
    private const string FreshNote = "The Mate began a new conversation: the last one was too long to go on with.";
    private const string House = "Run the tests before you open a pull request.\nWrite short commit messages.";
    private const string Newer = "Run the tests and the formatter before you open a pull request.";

    private static readonly BiometricGate _gate = new(new YesOwner());

    private static readonly AgentChoicesView _choices = new(
    [
        new("claude-code", "Claude Code", CanStart: true, Models: [new("claude-opus-5-6", "Opus 5.6"), new("claude-sonnet-5-6", "Sonnet 5.6")]),
        new("codex", "Codex", CanStart: true, Models: [new("gpt-codex", "GPT Codex")]),
        new("cursor", "Cursor", CanStart: false, Why: "Cursor isn't signed in on this computer."),
    ]);

    private static readonly DateTimeOffset _asked = new(2026, 1, 1, 9, 12, 0, TimeSpan.Zero);

    private static readonly MateAskView[] _asks =
    [
        new("01a", "crd_1", "waiting", "The export retries three times. May I raise it to five, or should it fail sooner?",
            "Codex on acme/shop", _asked, "typed"),
        new("01b", "crd_2", "waiting", "Which of the two pull requests goes first?", "Claude Code on acme/shop", _asked.AddMinutes(4), "typed"),
    ];

    private static Dictionary<string, Func<object>> SheetScreens(Func<string, HomeViewModel> home) => new(StringComparer.Ordinal)
    {
        ["9w-mate-orchestrator-sheet"] = () => Tapped(home("noted"), static tab => tab.Orchestrator.Open),
        ["9wa-mate-model-picker"] = () => Tapped(home("talk"), static tab => tab.Orchestrator.OpenModel),
        ["9wb-mate-start-fresh"] = () => Tapped(home("talk"), static tab => tab.Orchestrator.Fresh),
        ["9x-mate-instructions"] = () => Tapped(home("talk"), static tab => tab.Orchestrator.OpenInstructions),
        ["9xa-mate-instructions-changed"] = () => Changed(home("changes")),
        ["9y-mate-ask-pending"] = () => home("asks"),
        ["9ya-mate-ask-answer"] = () => Tapped(home("asks"), static tab => tab.Orchestrator.OpenAsks),
        ["9z-mate-fresh-note"] = () => home("noted"),
        ["9aa-mate-handoff-draft"] = () => HandedOver(home("talk")),
    };

    private static MatePorts Ports(string sample)
    {
        var (reads, changes) = (0, Is(sample, "changes"));
        return new("studio-mac", _gate, new StillClock())
        {
            Choices = static _ => Answer(_choices),
            Boards = static _ => Answer(new BoardsView([new("brd_1", "Shop", Columns: null), new("brd_2", "Phone app", Columns: null)])),
            ReadInstructions = (_, _) => Answer(new StandingInstructionsView(changes && reads++ > 0 ? Newer : House, string.Empty, "aa", "bb")),
            SaveInstructions = (body, _) => changes
                ? Task.FromResult<Result<SetStandingInstructionsResult>>(new Error("SND-INST-409", ErrorKind.Conflict, "changed"))
                : Answer(new SetStandingInstructionsResult(body.Board, body.Text.Length)),
            Asks = _ => Answer(Is(sample, "asks") ? _asks : []),
            Answer = static (_, _, _) => Answer(_asks[0]),
        };
    }

    private static Task<Result<T>> Answer<T>(T value) => Task.FromResult<Result<T>>(value);

    private static MateTab On(HomeViewModel home) => (MateTab)home.Pages.Single(static p => string.Equals(p.Label, "Mate", StringComparison.Ordinal)).Model;

    // a text was saved on the computer while another was typed here
    private static HomeViewModel Changed(HomeViewModel home)
    {
        var sheet = On(home).Orchestrator;
        sheet.OpenInstructions.Execute(parameter: null);
        sheet.Instructions.Draft = House + "\nAsk before you add a package.";
        sheet.Instructions.Save.Execute(parameter: null);
        return home;
    }

    private static HomeViewModel HandedOver(HomeViewModel home)
    {
        On(home).AcceptHandoff(new MatePromptContext("Look at the card \"Retry the order export when the bucket is slow\" and tell me what blocks it."));
        return home;
    }
}
