using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sandbox.Denials;
using Aw.Sindri.Core.Skills;
using Aw.Sindri.Core.Workflow.Engine.Runtime;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>The real <see cref="IAgentNodeRuntime"/> (PR 7): the launch, the session watch, the recovery and the close, each over the launcher and the agent runtime.</summary>
/// <param name="launching">Launches.</param>
/// <param name="watching">Watches.</param>
/// <param name="recovering">Reads the output folder.</param>
/// <param name="closing">Closes.</param>
/// <param name="asking">Reads whether the session waits on a permission prompt.</param>
/// <param name="files">The per-launch marker files (the takeover marker) and the denial counters; a node that ends with no report names what the sandbox refused (#3565).</param>
/// <param name="skills">Launches and watches a 'run_skill' node's session (#4915).</param>
internal sealed class AgentNodeRuntime(AgentNodeLaunching launching, AgentSessionWatch watching, AgentNodeRecovering recovering, AgentNodeClosing closing, AgentNodeAsking asking, AgentNodeFiles files, SkillNodeRuntime skills) : IAgentNodeRuntime
{
    public Task<TimeSpan> SlotWaited(AgentSlotWait ask, CancellationToken cancellationToken) => Task.FromResult(asking.SlotWaited(ask));

    public Task<TimeSpan> Down(AgentDownAsk ask, CancellationToken cancellationToken) => asking.Down(ask, cancellationToken);

    public Task<SkillNodeLaunched> LaunchSkill(AgentNodeRef node, CancellationToken cancellationToken) => skills.Launching.Launch(node, cancellationToken);

    public Task<SkillNodeEnded> WatchSkill(SkillWatch watch, Action heartbeat, CancellationToken cancellationToken) => skills.Watching.Watch(watch, heartbeat, cancellationToken);

    public Task<PrPublicationState> CheckPublication(PrPublication publication, CancellationToken cancellationToken) => skills.Publication.Check(publication, cancellationToken);

    public Task<PrPublicationState> AwaitPublication(PrPublication publication, Action heartbeat, CancellationToken cancellationToken) => skills.Publication.Await(publication, heartbeat, cancellationToken);

    public Task<AgentNodeLaunched> Launch(AgentNodeRef node, CancellationToken cancellationToken) => launching.Launch(node, cancellationToken);

    public Task<AgentSessionState> Watch(LaunchId launch, Action heartbeat, CancellationToken cancellationToken) => watching.Watch(launch, heartbeat, cancellationToken);

    public async Task<AgentNodeRecovered> Recover(AgentNodeRecover recover, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(recover);
        var recovered = await recovering.Recover(recover, cancellationToken).ConfigureAwait(false);
        if (recovered.Outputs is not null)
        {
            return recovered;
        }

        // why: a session a timer resumed, and a continuation on another agent, have launches of their own
        var address = NodeRunAddress.Of(recover.Node.Run, recover.Node.Node, recover.Node.ItemIndex);
        var launch = recover.Launch is { } given ? LaunchId.From(given) : recover.Node.Pivot ? address.PivotLaunch(recover.Node.PivotNumber) : address.Launch();
        return recovered with { Denials = DenialSummary.Line(await files.Denials.List(launch, cancellationToken).ConfigureAwait(false)) };
    }

    public Task<AgentNodeClosed> Close(AgentCloseRun run, CancellationToken cancellationToken) => closing.Close(run, cancellationToken);

    public Task<NodeSessionAsk?> WatchAsking(AgentNodeAskWatch watch, Action heartbeat, CancellationToken cancellationToken) => asking.Watch(watch, heartbeat, cancellationToken);

    public Task Hold(AgentNodeHeld held, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(held);
        files.Launches.MarkTakenOver(LaunchId.From(held.Launch), held.Held);
        return Task.CompletedTask;
    }
}
