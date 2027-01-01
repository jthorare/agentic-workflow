using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Skills;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>What a skill node's turn end means while the session's own background work still runs (issue 6198).</summary>
internal static class SkillBackgroundWork
{
    // why: an agent that waits for its own background work has not stopped without a result, so the owner isn't asked; its next turn end is read as any other
    internal static SkillResultDecision Own(ILaunchFiles files, LaunchId launch, SkillResultDecision decision)
    {
        if (!files.BackgroundRunning(launch) || (decision.Kind != SkillResultKind.Working && decision.Reason != SkillWaitReason.NoResult))
        {
            return decision;
        }

        if (decision.Kind == SkillResultKind.Working)
        {
            files.MarkOwnerWaiting(launch, waiting: false);   // the owner's prompt answered what the session had asked
        }

        return decision with { Kind = SkillResultKind.StillWaiting, Reason = null };
    }
}
