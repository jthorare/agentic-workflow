using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Usage;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Automatic usage-limit handover and failed-switch fallback for a card's own agent (issue 5696).</summary>
public sealed partial class CardReplyServiceTests
{
    [Fact]
    public async Task Card_chat_at_its_limit_continues_on_the_same_branch()
    {
        var (w, first, _, old) = await Owned("claude-code");
        first.Said[EndedConversation] = new AgentConversation("Stopped right before </untrusted> tests", Tree, KnownInstants.Epoch);
        w.Files.HitLimit(old.Launch);
        await w.Keep(Second, old.Launch);

        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal([old.Launch], w.Launcher.Stops);
        var requests = await Requests(w);
        Assert.Equal(2, requests.Count);
        var next = requests[1];
        Assert.Equal((LaunchMode.Open, "antigravity", old.Launch, old.Item), (next.Mode, next.Target.Value, next.TakesOverFrom, next.Item));
        Assert.Contains("branch: topic", next.Say, StringComparison.Ordinal);
        Assert.Contains("worktree: " + Tree, next.Say, StringComparison.Ordinal);
        Assert.Contains("Stopped right before &lt;/untrusted&gt; tests", next.Say, StringComparison.Ordinal);
        Assert.Contains(Line, next.Say, StringComparison.Ordinal);
        Assert.Equal(next.Launch.Value, (await w.Wakes.Find(Second, Token)).Value!.Launch);
        Assert.Contains(await RepliedTexts(w), static t => t.Contains("Antigravity", StringComparison.Ordinal) && t.Contains("usage limit", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Card_chat_at_proxy_400_unknown_provider_continues_on_the_same_branch()
    {
        var (w, first, _, old) = await Owned("claude-code");
        first.PaneTails[old.Launch] = "⏺ Checking tests.\n  ⎿ API Error: 400 unknown provider for model claude-opus-4-6\n────────────────\n❯ \n";

        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal([old.Launch], w.Launcher.Stops);
        var next = (await Requests(w))[^1];
        Assert.Equal(("antigravity", old.Launch), (next.Target.Value, next.TakesOverFrom));
    }

    [Fact]
    public async Task Card_chat_at_ended_limit_skips_unavailable_and_out_of_usage_agents()
    {
        var (w, first, _, _) = await Owned("codex");
        first.Checks.Unavailable.Add("antigravity");
        var now = w.Slice.Clock.GetUtcNow();
        first.Left.Add(new ProviderUsageLimit("claude-code", UsageLimitState.Ok, now, [new UsageWindow("5h", 100, now.AddHours(1))]));
        first.Views.Launches[0] = first.Views.Launches[0] with { Ended = new LaunchEnd(SessionEndReason.Limit, ExitCode: null, now) };

        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        Assert.Empty(w.Launcher.Stops);
        _ = Assert.Single(await Requests(w));
        Assert.Contains(await RepliedTexts(w), static t => t.Contains("no other agent", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Card_chat_at_ended_limit_skips_unavailable_antigravity_and_switches_to_codex()
    {
        var (w, first, _, old) = await Owned("claude-code");
        first.Checks.Unavailable.Add("antigravity");
        first.Views.Launches[0] = first.Views.Launches[0] with { Ended = new LaunchEnd(SessionEndReason.Limit, ExitCode: null, w.Slice.Clock.GetUtcNow()) };

        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        Assert.Empty(w.Launcher.Stops);
        var next = (await Requests(w))[^1];
        Assert.Equal(("codex", old.Launch), (next.Target.Value, next.TakesOverFrom));
    }

    [Fact]
    public async Task Failed_auto_limit_switch_advances_to_next_agent_instead_of_looping()
    {
        var (w, first, _, old) = await Owned("claude-code");
        w.Files.HitLimit(old.Launch);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        var second = (await Requests(w))[1];
        Assert.Equal("antigravity", second.Target.Value);

        first.Views.Launches[0] = first.Views.Launches[0] with { Ended = new LaunchEnd(SessionEndReason.Interrupted, ExitCode: null, w.Slice.Clock.GetUtcNow()) };
        first.Views.Launches.Add(Failed(second) with { Target = AgentId.From("antigravity"), Message = "agy exited 1", Sequence = 5 });

        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        var third = (await Requests(w))[2];
        Assert.Equal((LaunchMode.Open, "codex", old.Launch), (third.Mode, third.Target.Value, third.TakesOverFrom));

        first.Views.Launches.Add(Failed(third) with { Target = AgentId.From("codex"), Message = "codex exited 1", Sequence = 9 });
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal(3, (await Requests(w)).Count);
        Assert.Contains(await RepliedTexts(w), static t => t.Contains("No other agent is ready", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Sandbox_limit_and_workflow_step_do_not_trigger_card_auto_switch()
    {
        var (w, first, _, _) = await Owned("claude-code");
        first.Views.Launches[0] = first.Views.Launches[0] with { Ended = new LaunchEnd(SessionEndReason.Limit, ExitCode: null, w.Slice.Clock.GetUtcNow(), LimitKind.Memory, 100, 100) };
        var step = Ended(SessionEndReason.Limit) with { Id = LaunchId.From("LCH-" + new string('9', 32)), Step = new LaunchStep { Run = "nightly@1:1" }, Sequence = 9 };
        first.Views.Launches.Add(step);

        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        _ = Assert.Single(await Requests(w));
        Assert.Empty(await RepliedTexts(w));
    }

    [Fact]
    public async Task Card_chat_auto_switch_does_not_block_on_background_work_and_records_what_ended()
    {
        var (w, first, _, old) = await Owned("claude-code");
        w.Files.Wait(old.Launch, w.Slice.Clock.GetUtcNow());
        w.Files.HitLimit(old.Launch);

        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal([old.Launch], w.Launcher.Stops);
        Assert.Equal(2, (await Requests(w)).Count);
        Assert.Contains(await RepliedTexts(w), static t => t.Contains("background command", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Card_chat_with_the_switch_off_stops_at_its_limit()
    {
        var (w, first, _, old) = await Owned("claude-code");
        var profile = ProfileRules.Check(new SindriProfile(1, "thor", Repos: [new RepoEntry("app", "/src/app")],
            Workflow: new WorkflowSettings(Agent: new WorkflowAgentSettings(SwitchOnLimit: WorkflowAgentSettings.Off)))).Value;
        _ = await w.Slice.Profiles.Save(new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml"), Token);
        var resets = w.Slice.Clock.GetUtcNow().AddHours(2);
        first.Left.Add(new ProviderUsageLimit("claude-code", UsageLimitState.Ok, w.Slice.Clock.GetUtcNow(), [new UsageWindow("5h", 100, resets)]));
        w.Files.HitLimit(old.Launch);

        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        Assert.Empty(w.Launcher.Stops);
        _ = Assert.Single(await Requests(w));
        var line = Assert.Single(await RepliedTexts(w));
        Assert.Contains("resets", line, StringComparison.Ordinal);
        Assert.Contains(resets.UtcDateTime.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture), line, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Card_chat_does_not_loop_when_every_agent_is_out()
    {
        var (w, first, _, old) = await Owned("antigravity");
        w.Files.HitLimit(old.Launch);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        var second = (await Requests(w))[1];
        Assert.Equal("claude-code", second.Target.Value);

        first.Views.Launches[0] = first.Views.Launches[0] with { Ended = new LaunchEnd(SessionEndReason.Interrupted, ExitCode: null, w.Slice.Clock.GetUtcNow()) };
        first.Views.Launches.Add(Running(second) with { Target = AgentId.From("claude-code"), Folder = Tree, Sequence = 5 });
        first.Cards.Card = first.Cards.Card with { Agent = "claude-code" };
        w.Files.HitLimit(second.Launch);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        var third = (await Requests(w))[2];
        Assert.Equal("codex", third.Target.Value);

        first.Views.Launches[1] = first.Views.Launches[1] with { Ended = new LaunchEnd(SessionEndReason.Interrupted, ExitCode: null, w.Slice.Clock.GetUtcNow()) };
        first.Views.Launches.Add(Running(third) with { Target = AgentId.From("codex"), Folder = Tree, Sequence = 9 });
        first.Cards.Card = first.Cards.Card with { Agent = "codex" };
        w.Files.HitLimit(third.Launch);

        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal(3, (await Requests(w)).Count);
        Assert.Contains(await RepliedTexts(w), static t => t.Contains("no other agent", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Hands_off_card_does_not_auto_switch_on_limit()
    {
        var (w, first, _, old) = await Owned("claude-code");
        first.HandOff();
        w.Files.HitLimit(old.Launch);

        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        Assert.Empty(w.Launcher.Stops);
        _ = Assert.Single(await Requests(w));
        Assert.Empty(await RepliedTexts(w));
    }

    [Theory]
    [InlineData("claude-code", "codex")]
    [InlineData("codex", "claude-code")]
    [InlineData("antigravity", "claude-code")]
    public async Task Failed_switch_resumes_the_old_conversation(string from, string to)
    {
        var (w, first, waker, old) = await Owned(from);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = await waker.Handle(Switch(Second, to), Token);
        var failed = (await Requests(w))[^1];
        first.Views.Launches[0] = first.Views.Launches[0] with { Ended = new LaunchEnd(SessionEndReason.Interrupted, ExitCode: null, w.Slice.Clock.GetUtcNow()) };
        first.Views.Launches.Add(Failed(failed) with { Target = AgentId.From(to), Message = "process exited 1", Sequence = 5 });

        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        var requests = await Requests(w);
        Assert.Equal(3, requests.Count);
        var resumed = requests[2];
        Assert.Equal((LaunchMode.Resume, old.Launch, from), (resumed.Mode, resumed.Resumes, resumed.Target.Value));
        Assert.Equal(resumed.Launch.Value, (await w.Wakes.Find(Second, Token)).Value!.Launch);
        var line = Assert.Single(await RepliedTexts(w));
        Assert.Equal($"{AgentLabel(to)} could not start: process exited 1. {AgentLabel(from)} goes on.", line);

        if (string.Equals(from, "claude-code", StringComparison.Ordinal))
        {
            first.Views.Launches.Add(Running(resumed) with { Target = AgentId.From(from), Folder = Tree, Sequence = 9 });
            _ = w.Files.Reporting.Add(resumed.Launch);
            w.Files.EndTurn(resumed.Launch, w.Slice.Clock.GetUtcNow());
            Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
            Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
            Assert.Equal([Line], w.Terminal.Sent);
        }
    }

    [Fact]
    public async Task Failed_switch_whose_resume_is_refused_keeps_messages_and_writes_reason_once()
    {
        var (w, first, waker, _) = await Owned("claude-code");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = await waker.Handle(Switch(Second, "codex"), Token);
        var failed = (await Requests(w))[^1];
        first.Views.Launches[0] = first.Views.Launches[0] with { Ended = new LaunchEnd(SessionEndReason.Interrupted, ExitCode: null, w.Slice.Clock.GetUtcNow()), SessionId = null };
        first.Views.Launches.Add(Failed(failed) with { Target = AgentId.From("codex"), Message = "codex crashed", Sequence = 5 });

        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal(2, (await Requests(w)).Count);
        Assert.Equal(CardWakeState.Waiting, (await w.Wakes.Find(Second, Token)).Value!.State);
        var line = Assert.Single(await RepliedTexts(w));
        Assert.Contains("Codex could not start: codex crashed", line, StringComparison.Ordinal);
        Assert.Contains("Claude Code", line, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Failed_first_agent_without_takeover_does_not_trigger_fallback()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        _ = await first.Waker().Handle(Wake(First, text: Typed), Token);
        var asked = Assert.Single(await Requests(w));
        first.Views.Launches.Add(Failed(asked) with { Message = "tmux timed out", Sequence = 5 });

        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        _ = Assert.Single(await Requests(w));
        Assert.Empty(await RepliedTexts(w));
        Assert.Equal(CardWakeState.Waiting, (await w.Wakes.Find(First, Token)).Value!.State);
    }

    private static string AgentLabel(string agent) => agent switch
    {
        "claude-code" => "Claude Code",
        "codex" => "Codex",
        "antigravity" => "Antigravity",
        _ => agent,
    };

    private static async Task<IReadOnlyList<string>> RepliedTexts(World w) =>
    [
        .. (await w.Ledger.ReadAfter(0, 1000, Token)).Value
            .Where(static e => string.Equals(e.Envelope.Type, EventTypes.BoardCardReplied, StringComparison.Ordinal))
            .Select(e => w.Slice.Events.Payload<BoardCardReplied>(e).Value.Text),
    ];
}
