using System.Net;
using Avalonia.Headless;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Mate;

/// <summary>The Mate's sheet over the real client: another model, a new conversation, and messages from other tabs.</summary>
[Lane(TestLane.Integration)]
public sealed class MateOrchestratorTests : IDisposable
{
    private const string Running = """{"state":"running","session":"snd-mate","provider":"claude-code","model":"opus"}""";
    private const string Noted = """{"state":"running","session":"snd-mate","provider":"claude-code","model":"opus","note":"A new conversation: the last one was too long."}""";
    private const string Choices = """{"agents":[{"id":"claude-code","name":"Claude Code","canStart":true,"models":[{"id":"opus","name":"Opus"},{"id":"sonnet","name":"Sonnet"}]},{"id":"cursor","name":"Cursor","canStart":false,"why":"Not signed in."}]}""";

    private readonly CannedSindri _sindri = new();
    private readonly HttpClient _http;
    private readonly FakeAppLock _owner = new() { Name = "Touch ID" };
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);

    public MateOrchestratorTests()
    {
        _http = new HttpClient(_sindri);
        _sindri.On("GET /sindri/mate", Running);
        _sindri.On("GET /sindri/mate/messages", """{"conversation":"a","state":"idle","messages":[{"seq":1,"from":"mate","at":"2026-01-01T00:00:00Z","text":"Hello."}]}""");
        _sindri.On("GET /sindri/mate/asks", "[]");
        _sindri.On("GET /sindri/agent-choices", Choices);
    }

    public void Dispose()
    {
        _http.Dispose();
        _sindri.Dispose();
    }

    [Fact]
    public async Task A_switch_is_sent_once_and_only_after_the_owner_confirms_it()
    {
        using var tab = await Open();
        var picker = await Picker(tab);
        _sindri.On("POST /sindri/mate/switch", Running.Replace("opus", "sonnet", StringComparison.Ordinal));
        Assert.False(picker.CanSwitch);
        picker.Groups[0].Models.Single(static m => string.Equals(m.Label, "Sonnet", StringComparison.Ordinal)).Open.Execute(parameter: null);
        Assert.Equal((true, "Confirm with Touch ID to switch."), (picker.CanSwitch, picker.Check));

        _owner.Passes = false;
        await picker.Switch.Run();
        Assert.Equal((0, MatePage.Model), (Count("POST /sindri/mate/switch"), tab.Orchestrator.Page));
        Assert.Contains("stays as it is", picker.Status, StringComparison.Ordinal);

        _owner.Passes = true;
        await picker.Switch.Run();

        Assert.Equal((1, MatePage.None, "sonnet"), (Count("POST /sindri/mate/switch"), tab.Orchestrator.Page, tab.Mate.Model));
        Assert.Equal("""{"provider":"claude-code","model":"sonnet"}""", Assert.Single(_sindri.Sent));
        Assert.Contains("Claude Code · sonnet", _owner.Reasons[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_a_passcode_nothing_can_be_switched()
    {
        _owner.IsAvailable = false;
        using var tab = await Open();
        var picker = await Picker(tab);
        picker.Groups[0].Models[^1].Open.Execute(parameter: null);

        Assert.False(picker.CanSwitch);
        await picker.Switch.Run();

        Assert.Contains("passcode", picker.Check, StringComparison.Ordinal);
        Assert.Equal(0, Count("POST /sindri/mate/switch"));
    }

    [Fact]
    public async Task A_refused_switch_says_why_on_the_page_and_the_Mate_stays()
    {
        using var tab = await Open();
        var picker = await Picker(tab);
        _sindri.On("POST /sindri/mate/switch", """{"code":"SND-MATE-002","detail":"Sonnet has no usage left."}""", HttpStatusCode.ServiceUnavailable);
        picker.Groups[0].Models.Single(static m => string.Equals(m.Label, "Sonnet", StringComparison.Ordinal)).Open.Execute(parameter: null);

        await picker.Switch.Run();

        Assert.Equal("opus", tab.Mate.Model);
        Assert.Contains("Couldn't switch the Mate: ", tab.Mate.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_picker_says_that_it_reads_that_it_is_empty_and_that_it_failed()
    {
        using var tab = await Open();
        var hold = _sindri.Hold("GET /sindri/agent-choices");
        tab.Orchestrator.OpenModel.Execute(parameter: null);
        var picker = tab.Orchestrator.Picker;
        Assert.True(picker.IsLoading);
        hold.SetResult();
        await picker.Reload.Fresh();
        Assert.Equal((false, null, "Not signed in."), (picker.IsLoading, picker.Problem, picker.Groups[1].Why));

        _sindri.On("GET /sindri/agent-choices", """{"agents":[]}""");
        await picker.Reload.Run();
        Assert.Equal("No models configured on studio-mac.", picker.Problem);
        _sindri.On("GET /sindri/agent-choices", string.Empty, HttpStatusCode.NotFound);
        await picker.Reload.Run();
        Assert.Equal("Update Sindri on studio-mac to use the model picker.", picker.Problem);
        _sindri.On("GET /sindri/agent-choices", Choices);
        await picker.Reload.Run();
        Assert.Null(picker.Problem);
    }

    [Fact]
    public async Task A_new_conversation_is_asked_about_confirmed_and_sent_once_with_fresh()
    {
        using var tab = await Open();
        _sindri.On("POST /sindri/mate/restart", Noted);
        await tab.Orchestrator.Open.Run();
        await tab.Orchestrator.Fresh.Run();
        Assert.Equal((MatePage.None, true, "Start a new conversation?", "Keep it", true), (tab.Orchestrator.Page, tab.Mate.IsAsking, tab.Mate.Question, tab.Mate.NoLabel, tab.Mate.YesStops));
        Assert.Contains("Touch ID", tab.Mate.Consequence, StringComparison.Ordinal);

        _owner.Passes = false;
        await tab.Mate.Confirm.Run();
        Assert.Equal((true, 0), (tab.Mate.IsAsking, Count("POST /sindri/mate/restart")));
        _owner.Passes = true;
        await tab.Mate.Confirm.Run();

        Assert.Equal((1, "?fresh=true"), (Count("POST /sindri/mate/restart"), _sindri.Queries.Single(static q => q.Contains("fresh", StringComparison.Ordinal))));
        Assert.Equal((true, "A new conversation: the last one was too long.", "opus"), (tab.ShowsNote, tab.Mate.Note, tab.Orchestrator.Label));
        await tab.Orchestrator.HideNote.Run();
        Assert.False(tab.ShowsNote);
        await tab.Mate.Reload.Run();
        Assert.False(tab.ShowsNote);
    }

    [Fact]
    public async Task A_plain_restart_after_a_fresh_question_keeps_the_conversation()
    {
        using var tab = await Open();
        _sindri.On("POST /sindri/mate/restart", Running);
        await tab.Orchestrator.Fresh.Run();
        await tab.Mate.Keep.Run();
        await tab.Orchestrator.Restart.Run();
        Assert.Equal("Restart the Mate?", tab.Mate.Question);

        await tab.Mate.Confirm.Run();

        Assert.Equal(1, Count("POST /sindri/mate/restart"));
        Assert.DoesNotContain(_sindri.Queries, static q => q.Contains("fresh", StringComparison.Ordinal));
        Assert.Empty(_owner.Asked);
    }

    [Fact]
    public Task A_message_from_another_tab_and_a_chip_wait_in_the_box_and_lose_nothing_typed() => OnUi(async () =>
    {
        using var tab = await Open();
        Assert.True(tab.ShowsChips);
        tab.Chips[0].Open.Execute(parameter: null);
        Assert.Equal((false, MateWords.Chips[0].Prompt), (tab.ShowsChips, tab.Chat.Draft));

        tab.Chat.Draft = "half a thought";
        await tab.OpenTerminal.Run();
        tab.AcceptHandoff(new MatePromptContext("Look at card 7."));
        tab.AcceptHandoff(new MatePromptContext("Look at card 7."));

        Assert.Equal("half a thought\n\nLook at card 7.", tab.Chat.Draft);
        Assert.True(tab.ShowsChat);
        tab.IsWide = true;
        Assert.Equal("half a thought\n\nLook at card 7.", tab.Chat.Draft);
        tab.IsWide = false;
        Assert.Equal("half a thought\n\nLook at card 7.", tab.Chat.Draft);

        Assert.Equal(0, Count("POST /sindri/mate/messages"));
    });

    // why: the terminal makes real controls, which only the headless session's thread may do (#6920)
    private static Task<bool> OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(MateOrchestratorTests).Assembly).Dispatch(
        async () =>
        {
            await body();
            return true;
        },
        TestContext.Current.CancellationToken);

    private int Count(string route) => _sindri.Calls.Count(c => string.Equals(c, route, StringComparison.Ordinal));

    private static async Task<MateModelPickerViewModel> Picker(MateTab tab)
    {
        await tab.Orchestrator.OpenModel.Run();
        await tab.Orchestrator.Picker.Reload.Fresh();
        return tab.Orchestrator.Picker;
    }

    private async Task<MateTab> Open()
    {
        var secrets = new InMemoryLinkSecrets(new FakeStepGate());
        var computer = new Computer(ComputerId.Create("studio").Value, "studio-mac", "studio-mac.local", "dev");
        await secrets.Save(computer.Id, new StoredLink { Credential = new DeviceCredential("device-secret") }, TestContext.Current.CancellationToken);
        var context = new PhoneTabContext(computer, RemoteSindri.Client(_http, secrets, computer.Id, _clock), static () => RemoteSindri.Address(5000), _owner, secrets, _clock, static _ => { });
        var tab = MateTab.For(context);
        tab.Shown(on: true);
        await tab.Reload.Run();
        for (var i = 0; i < 200 && tab.Chat.Lines.Count == 0; i++)
        {
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }

        return tab;
    }
}
