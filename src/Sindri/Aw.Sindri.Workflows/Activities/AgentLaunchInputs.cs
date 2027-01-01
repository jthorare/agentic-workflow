using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Skills;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Workflow.Engine.Runtime;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>The ports a launch reads beside the target and the launcher, grouped to keep <see cref="AgentLaunching"/> small.</summary>
/// <param name="Contents">Reads the stored 'fact:lensQueue' whose head lens a 'lenses' bundle holds, the stored 'fact:workspace', and the facts a Step declares as inputs.</param>
/// <param name="Instructions">What each Step that has instructions is told to do.</param>
/// <param name="Scrubber">Removes secrets from the facts written into a Step's run directory.</param>
/// <param name="SkillBlocks">The loaded skill blocks (skill flows spec §3.2); none in a host that loads none.</param>
/// <param name="Clock">The time a skill launch started, which its result file must be newer than.</param>
/// <param name="ResultFolders">Names the folders a skill result's path outputs may lie in; null on a box with no sandbox.</param>
internal sealed record AgentLaunchInputs(IFactContents Contents, IEnumerable<IAgentStepInstructions> Instructions, ITextScrubber Scrubber, IEnumerable<ISkillBlocks> SkillBlocks, TimeProvider Clock, ISkillResultFolders? ResultFolders = null);
