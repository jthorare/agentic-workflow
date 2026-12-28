using System.Text.Json.Nodes;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Skills;
using Aw.Sindri.Core.Workflow.Engine.Runtime;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>The pure half of a 'run_skill' node's launch (#4915): a 'run_agent' node's request whose seed is the skill's invocation alone, with the inputs as files and the turn markers the result read needs.</summary>
public static class RunSkillLaunches
{
    /// <summary>The launcher's request. The 'github' host group and the push credential come only with a block that pushes and the owner's approval of that push; every other skill session reaches no GitHub host.</summary>
    /// <param name="address">The node run.</param>
    /// <param name="target">Where it runs: the item, the agent and the repo checkout.</param>
    /// <param name="config">The node's repo, agent, timeout and connections, as a 'run_agent' config.</param>
    /// <param name="launch">The skill block's launch with its input values.</param>
    /// <param name="pushApproved">True when the block pushes and the owner approved that push.</param>
    /// <returns>The request.</returns>
    public static LaunchRequest RequestFor(NodeRunAddress address, AgentStepTarget target, RunAgentConfig config, SkillLaunch launch, bool pushApproved)
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(launch);
        var pushes = pushApproved && launch.Block.Pushes && !launch.Trial;
        // why: the run directory is the launcher's ('$AW_SINDRI_RUN_DIR'); the session has the variable, so the seed names it
        var seed = SkillSeed.Render(launch, "$" + StepEnvironment.RunDirectory);
        var files = launch.Inputs.ToDictionary(static p => p.Key + ".json", static p => JsonValue.Create(p.Value).ToJsonString(), StringComparer.Ordinal);
        // why: a skill's seed is one '/skill args' line, so text after it becomes its arguments: a skill launch gets no repo rules (issue 6324)
        var request = RunAgentLaunches.WithPush(RunAgentLaunches.RequestFor(address, target with { RepoRules = null }, config, seed, pushes ? ["github"] : []), pushes);
        var step = request.Step ?? throw new InvalidOperationException("RunAgentLaunches.RequestFor always sets the Step");
        var policy = (step.Policy ?? throw new InvalidOperationException("RunAgentLaunches.RequestFor always sets the policy")) with { TurnMarkers = true, DeniedTools = null };   // why: a skill session may ask: its turn end is shown in Needs you and its owner answers (issue 6647 denies the question tool for 'run_agent' only)
        return request with
        {
            Step = step with { Policy = policy, Ref = new StepRef(address.Node.Value, "run_skill"), Facts = files },
            Skill = launch,
        };
    }
}
