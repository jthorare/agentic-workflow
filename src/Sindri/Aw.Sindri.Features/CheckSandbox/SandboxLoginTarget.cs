using Aw.Kernel;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Features.CheckSandbox;

/// <summary>The agent Steps run on this box and the profile's sandbox section: shared by the login probe and the fixture login.</summary>
internal static class SandboxLoginTarget
{
    /// <summary>A floor for how long the login must stay valid: a Step's own wall time is only known at launch.</summary>
    internal static readonly TimeSpan Needed = TimeSpan.FromMinutes(30);

    /// <summary>The agent Steps run (<see cref="StepAgent"/>) when it is installed, approved for Steps and its policy form is expressible; null otherwise.</summary>
    internal static async ValueTask<(AgentId Target, SandboxSettings? Settings)?> Find((ILaunchSetup Setup, IAgentCatalog Catalog) agents, IApprovedProfile approved, AgentPicker? picker, CancellationToken cancellationToken)
    {
        var profile = await approved.Latest(cancellationToken).ConfigureAwait(false);
        var loaded = profile.IsError ? null : profile.Value;
        if (loaded is null || await StepAgent(loaded.Profile, picker, cancellationToken).ConfigureAwait(false) is not { } agent)
        {
            return null;
        }

        var shown = await agents.Setup.Show(only: null, cancellationToken).ConfigureAwait(false);
        return Runnable(shown, agent) && agents.Catalog.Resolve(agent)?.PolicyForm is PolicyForm.ClaudeSettingsFile or PolicyForm.CodexOverrides or PolicyForm.Antigravity ? (agent, loaded.Profile.Sandbox) : null;
    }

    /// <summary>The profile's 'workflow.agent.target', else the first agent of the agreed order that can start here (L21); null when there is none.</summary>
    internal static async ValueTask<AgentId?> StepAgent(SindriProfile? profile, AgentPicker? picker, CancellationToken cancellationToken)
    {
        if (profile?.Workflow?.Agent?.Target is { } target)
        {
            return target;
        }

        return picker is not null && await picker.First(cancellationToken).ConfigureAwait(false) is { IsSuccess: true, Value: var first } ? first.Agent : null;
    }

    private static bool Runnable(Result<LaunchShowReport> shown, AgentId agent) => shown.IsSuccess && shown.Value.Entries.Any(e => e.Id == agent && e.ResolvedBin is not null && e.StepOk);
}
