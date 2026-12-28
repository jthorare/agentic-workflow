using System.Globalization;
using System.Text.Json;
using Avalonia.Controls;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Start;
using Aw.Sindri.Ui.Phone.Storage;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0136 // why: the raw strings are JSON, where a line end changes nothing

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>From the plus button to the new session's terminal, against a computer that answers a paired phone.</summary>
[Trait("Lane", "unit")]
public sealed class StartFlowTests
{
    private const string LastStart = "GET /sindri/sessions/last-start";
    private const string Post = "POST /sindri/sessions";
    private const string Choices = """{"repo":"api","agent":"claude-code","repos":[{"name":"api","onboarded":true}],"agents":[{"id":"claude-code","label":"Claude Code","installed":true,"signedIn":true}]}""";

    // A phone's answer names no host.
    private const string Started = """{"id":"sindri-a","actId":"a","state":"starting"}""";

    private readonly PhoneRig _rig = new(new SavedComputer(PhoneRig.Studio, HasKey: true));
    private readonly List<WallTarget> _opened = [];

    public StartFlowTests()
    {
        _rig.Tabs = [new("Wall", Wall, static () => new object())];
        _rig.Sindri.On("GET /sindri/sessions", Sessions(tmux: null));
        _rig.Sindri.On(LastStart, Choices);
        _rig.Sindri.On(Post, Started);
    }

    [Fact]
    public void The_plus_button_starts_an_agent_and_its_terminal_opens_on_the_Wall() => _rig.Run(async () =>
    {
        var (home, wall, form) = await Opened();
        form.Prompt = "fix it";
        _rig.Clock.Advance(TimeSpan.FromMilliseconds(500));
        Assert.Equal("fix it", _rig.Store.Data.Computers[0].StartPrompt);

        await form.Go.Run();

        Assert.Null(home.Sheet);
        Assert.Null(_rig.Store.Data.Computers[0].StartPrompt);
        var actId = ActId(_rig.Sindri.Sent[^1]);
        _rig.Sindri.On("GET /sindri/sessions", Sessions("sindri-" + actId));
        await wall.Reload.Run();
        Assert.Equal(string.Empty, wall.Message);
        Assert.Equal("started", _opened[^1].Id);
    });

    [Fact]
    public async Task A_paired_phones_answer_names_no_host_and_is_still_a_start()
    {
        using var http = new HttpClient(_rig.Sindri);
        var client = RemoteSindri.Client(http, new InMemoryLinkSecrets(new FakeStepGate()), PhoneRig.Studio.Id, _rig.Clock);

        var answer = await client.Start(RemoteSindri.Address(5000), new StartAgentRequest("api", "codex", Prompt: null, Worktree: false, "a1234567"), TestContext.Current.CancellationToken);

        Assert.True(answer.IsSuccess);
        Assert.Equal("sindri-a", answer.Value.Id);
        Assert.Null(answer.Value.Host);
    }

    [Fact]
    public void A_start_goes_on_after_Back_and_the_form_keeps_its_state() => _rig.Run(async () =>
    {
        var (home, wall, form) = await Opened();
        var held = _rig.Sindri.Hold(Post);
        form.Prompt = "fix it";
        var start = form.Go.Run();

        home.CloseSheet.Execute(parameter: null);
        await wall.StartAgent!.Run();

        Assert.Same(form, home.Sheet!.Model);
        Assert.False(form.CanStart);
        home.CloseSheet.Execute(parameter: null);
        held.SetResult();
        await start;
        Assert.Equal(string.Empty, form.Prompt);

        // why: Back was tapped, so the wall does not jump to the new agent
        _rig.Sindri.On("GET /sindri/sessions", Sessions("sindri-" + ActId(_rig.Sindri.Sent[^1])));
        await wall.Reload.Run();
        Assert.Equal("other", _opened[^1].Id);
    });

    [Fact]
    public void A_dropped_connection_is_checked_with_the_same_start() => _rig.Run(async () =>
    {
        var (home, _, form) = await Opened();
        _rig.Sindri.Drop(Post);
        form.Prompt = "fix it";
        await form.Go.Run();
        Assert.True(form.IsUnsure);

        _rig.Sindri.On(Post, Started);
        await form.Go.Run();

        Assert.Equal(2, _rig.Sindri.Sent.Count);
        Assert.Equal(_rig.Sindri.Sent[0], _rig.Sindri.Sent[1]);
        Assert.Null(home.Sheet);
    });

    [Fact]
    public void An_older_Sindri_is_named() => _rig.Run(async () =>
    {
        _rig.Sindri.On(LastStart, """{"repo":"api","agent":"claude-code"}""");

        var (_, _, form) = await Opened();

        await _rig.Until(() => form.NoForm is not null);
        Assert.Equal("Update Sindri on the computer to start agents from here.", form.NoForm);
    });

    [Fact]
    public void A_start_under_way_when_the_app_was_ended_is_sent_again_with_the_same_key()
    {
        byte[] left = [];
        _rig.Run(async () =>
        {
            var (_, _, form) = await Opened();
            _ = _rig.Sindri.Hold(Post);
            form.Prompt = "fix it";
            _ = form.Go.Run();
            await _rig.Until(() => _rig.Sindri.Sent.Count == 1);
            left = PhoneStorage.Write(_rig.Store.Data);
        });
        var (saved, _) = PhoneStorage.ReadPhone(left);
        var next = new PhoneRig(saved!.Computers[0]) { Tabs = _rig.Tabs };
        next.Sindri.On("GET /sindri/sessions", Sessions(tmux: null));
        next.Sindri.On(LastStart, Choices);
        next.Sindri.On(Post, Started);

        next.Run(async () =>
        {
            var (home, _, form) = await Opened(next);
            Assert.True(form.IsUnsure);
            await form.Go.Run();
            Assert.Null(home.Sheet);
        });

        Assert.Equal(_rig.Sindri.Sent[0], Assert.Single(next.Sindri.Sent));
    }

    [Fact]
    public void A_start_without_an_answer_for_30_seconds_says_it_may_still_be_starting() => _rig.Run(async () =>
    {
        var (_, _, form) = await Opened();
        var held = _rig.Sindri.Hold(Post);
        var start = form.Go.Run();

        _rig.Clock.Advance(TimeSpan.FromSeconds(29));
        Assert.Equal("Starting...", form.Status);
        _rig.Clock.Advance(TimeSpan.FromSeconds(1));
        await start;

        Assert.Equal("It may still be starting.", form.Status);
        held.SetResult();
    });

    [Fact]
    public void A_typed_prompt_is_written_at_once_when_the_form_or_the_app_leaves() => _rig.Run(async () =>
    {
        var (home, _, form) = await Opened();
        form.Prompt = "half";

        home.CloseSheet.Execute(parameter: null);

        Assert.Equal("half", _rig.Store.Data.Computers[0].StartPrompt);
        form.Prompt = "half typed";
        var left = _rig.App.Leave();
        Assert.Equal("half typed", _rig.Store.Data.Computers[0].StartPrompt);
        await left;
    });

    [Fact]
    public void The_typed_prompt_is_there_after_the_app_was_closed()
    {
        _rig.Store.Data = _rig.Store.Data with { Computers = [_rig.Store.Data.Computers[0] with { StartPrompt = "half typed" }] };
        _rig.Run(async () =>
        {
            var (_, _, form) = await Opened();

            Assert.Equal("half typed", form.Prompt);
        });
    }

    private PhoneWallViewModel Wall(PhoneTabContext context) => PhoneTabs.Offer(
        new PhoneWallViewModel(token => context.Api.Sessions(context.Address(), new SessionQuery(), token), Terminal, context.Clock), context);

    private Silent Terminal(WallTarget target)
    {
        _opened.Add(target);
        return new Silent();
    }

    private async Task<(HomeViewModel Home, PhoneWallViewModel Wall, StartViewModel Form)> Opened(PhoneRig? other = null)
    {
        var rig = other ?? _rig;
        await rig.Paired(PhoneRig.Studio);
        await rig.Tap();
        var home = await rig.Until<HomeViewModel>();
        await rig.Until(() => home.IsLive);
        var wall = Assert.IsType<PhoneWallViewModel>(home.Pages[0].Model);
        await wall.StartAgent!.Run();
        var form = Assert.IsType<StartViewModel>(home.Sheet!.Model);
        await rig.Until(() => form.HasChoices || form.NoForm is not null);
        return (home, wall, form);
    }

    private static string ActId(string body)
    {
        using var sent = JsonDocument.Parse(body);
        return sent.RootElement.GetProperty("actId").GetString()!;
    }

    private static string Sessions(string? tmux)
    {
        static string Row(string id, string host) => string.Format(
            CultureInfo.InvariantCulture,
            """{{"ref":"claude-code/{0}","provider":"claude-code","providerLabel":"Claude","id":"{0}","idKnown":true,"state":"running","asking":null,"stateSource":"hook","estimated":false,"repo":null,"worktree":null,"host":{{"kind":"tmux","label":"tmux","socketKind":null,"attachedClients":0,"terminal":null,"session":{1},"pane":null,"socket":null}},"lane":null,"launchId":null,"startedAt":null,"since":"2026-01-01T00:00:00Z","focus":{{"method":"none","possible":false,"why":null}},"title":null,"pid":null}}""",
            id,
            host);
        var rows = tmux is null ? Row("other", "null") : Row("other", "null") + "," + Row("started", "\"" + tmux + "\"");
        return $$"""{"sessions":[{{rows}}],"recentlyEnded":[],"problems":[],"counts":{"live":1,"asking":0,"outsideWorkflow":0},"empty":null,"asOf":"2026-01-01T00:00:00Z"}""";
    }

    private sealed class Silent : IWallTerminal
    {
        public Control View => null!;

        public void Dispose()
        {
        }
    }
}
