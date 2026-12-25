using Aw.Kernel.Testing;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The case the waiting reply is for: the agent has stopped, the person answers, and the session comes back.</summary>
public sealed partial class CardReplyServiceTests
{
    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task A_reply_to_a_stopped_agent_reaches_the_launch_that_resumes_it()
    {
        var home = Path.Combine(_home.Path, "launcher");
        var options = new LauncherOptions(home);
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var launcher = new Launcher(new LauncherParts(new AgentCatalog([AgentEntries.ClaudeCode]), _ => new FakeSessionHost(), new FakeTerminalViewer(), options, clock)
        {
            ResolveBin = static (_, _) => ValueTask.FromResult<string?>(null),
        });
        var step = new StepArgs(Model: null, new StepPolicy(["Read"], StepPermissionMode.ReadOnly, WritablePath: null), new StepRef("build", "agent"));
        _ = Directory.CreateDirectory(home);
        _ = await launcher.Launch(A.LaunchRequest().WithLaunch(_launch).InDirectory(home).Unattended(step).Build(), Token);
        _ = await launcher.Stop(_launch, Token);

        const string Conversation = "5e55e55e-0000-4000-8000-000000000001";
        var w = await World.Start(_home.Path, new LaunchFileStore(options), "claude-code/" + Conversation);
        w.Views.Session = SessionId.From(Conversation);
        _ = w.Views.Ended.Add(_launch);
        _ = w.Views.Unborn.Add(_runLaunch);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var card = (await w.Cards.Get(_card, Token)).Value!;
        var offered = (await w.Targets.Waitable(card, Token)).Value;

        Assert.NotNull(offered);
        var queued = await w.Replies.Handle(new ReplyToCardRequest(_card.Value, First, Line, ExpectedVersion: 1, offered.Value.Token, _queued), Token);
        Assert.Equal("queued", queued.Value.Outcome);

        _ = await launcher.Launch(A.LaunchRequest().WithLaunch(_runLaunch).InDirectory(home).Unattended(step).Build(), Token);
        _ = w.Views.Unborn.Remove(_runLaunch);
        // what the resumed agent's Stop hook does at the end of its turn
        _ = Directory.CreateDirectory(options.LaunchesDirectory);
        await File.WriteAllTextAsync(Path.Combine(options.LaunchesDirectory, LaunchFiles.TurnEndedName(_runLaunch)), string.Empty, Token);
        Assert.True((await w.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal([_runLaunch], w.Terminal.SentTo);
    }
}
