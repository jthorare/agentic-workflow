using Aw.Sindri.Core.Skills;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>What 'LaunchSkillNode' returns (#4915): the launch as a 'run_agent' node's, what the result watch is given, or the fenced stand-in of a test run that starts no agent.</summary>
/// <param name="Started">The launch's outcome, the node's interpolated config for its row and its timeout.</param>
/// <param name="Watch">The launch, the skill block and the run directory its result file is in; null when no session started.</param>
/// <param name="TestOutput">In a test run without agents: the node's stand-in output as JSON ("would have: run skill ..." and a placeholder per output); null otherwise.</param>
/// <param name="TestTaken">The branches the stand-in takes: 'out' and the block's success outcome; null otherwise.</param>
/// <param name="Publication">For a live address-review launch: the PR its fix has to reach before the node is done; null otherwise.</param>
internal sealed record SkillNodeLaunched(AgentNodeLaunched Started, SkillWatch? Watch, string? TestOutput = null, IReadOnlyList<string>? TestTaken = null, PrPublication? Publication = null);
