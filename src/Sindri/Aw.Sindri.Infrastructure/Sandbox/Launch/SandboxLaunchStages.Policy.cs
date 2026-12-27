using Aw.Kernel;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sandbox.Plan;
using Aw.Sindri.Infrastructure.Launch;

namespace Aw.Sindri.Infrastructure.Sandbox.Launch;

/// <summary>The settings and policy files a launch's sandbox can read (the part of <see cref="SandboxLaunchStages"/> that writes and moves them).</summary>
internal sealed partial class SandboxLaunchStages
{
    /// <inheritdoc/>
    public ValueTask<Result<PolicyFiles>> WritePolicy(SandboxRequest request, SandboxPlan plan, string sessionHome, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(plan);
        _plans[plan.Launch] = (plan, request.Target);
        var token = agentTokens.Write(plan.Launch, sessionHome);   // before the wrap binds the folder
        if (token.IsError)
        {
            return ValueTask.FromResult<Result<PolicyFiles>>(token.Error);
        }

        if (request.Policy is not { } policy)
        {
            var hooks = StepPolicyFile.PathFor(inputs.PolicyDirectory(), plan.Launch);
            if (!File.Exists(hooks))
            {
                return Done(MovedStartHook(plan, sessionHome));
            }

            // why: a launch with no policy has a file only as a person's resumed session: the turn hooks, moved to where the sandbox can read them
            var moved = StepPolicyFile.WritePersons(PolicyFiles.FolderFor(plan, sessionHome), plan.Launch);
            StepPolicyFile.Delete(inputs.PolicyDirectory(), plan.Launch);
            return Done(new PolicyFiles([], hooks, moved));
        }

        var form = inputs.PolicyFormOf(request.Target);
        if (form == PolicyForm.ClaudeSettingsFile)
        {
            var from = StepPolicyFile.PathFor(inputs.PolicyDirectory(), plan.Launch);
            var to = StepPolicyFile.Write(PolicyFiles.FolderFor(plan, sessionHome), plan.Launch, policy, SandboxPolicyOverlay.From(plan));
            StepPolicyFile.Delete(inputs.PolicyDirectory(), plan.Launch);   // the launcher's copy has no plan in it and the sandbox can't read it
            StepPolicyFile.NoteHooks(inputs.PolicyDirectory(), plan.Launch);
            return Done(new PolicyFiles([], from, to));
        }

        return Done(form == PolicyForm.CodexOverrides ? new PolicyFiles(SandboxPolicyFiles.CodexOverrides(policy, plan.Mechanism)) : PolicyFiles.None);
    }

    // why: a session a person opened fresh has the one start hook, which the sandbox must be able to read too
    private PolicyFiles MovedStartHook(SandboxPlan plan, string sessionHome)
    {
        var start = StepPolicyFile.StartPathFor(inputs.PolicyDirectory(), plan.Launch);
        if (!File.Exists(start))
        {
            return PolicyFiles.None;
        }

        var moved = StepPolicyFile.WriteStart(PolicyFiles.FolderFor(plan, sessionHome), plan.Launch);
        _ = OwnerOnly.TryDelete(start);
        return new PolicyFiles([], start, moved);
    }
}
