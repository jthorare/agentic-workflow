using Aw.Kernel;
using Aw.Sindri.Core.Instructions;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>What the owner chose for the Mate: the live profile's harness and watch flag, and the standing instructions.</summary>
/// <param name="profile">The live profile; null takes the defaults.</param>
/// <param name="standing">The standing instructions; null adds none.</param>
internal sealed class MateOwnerChoices(IProfileSource? profile, IStandingInstructions? standing)
{
    private static readonly AgentId _claudeCode = AgentId.From("claude-code");

    /// <summary>Gets the choices of a Mate nothing was chosen for.</summary>
    public static MateOwnerChoices None { get; } = new(profile: null, standing: null);

    /// <summary>The harness to start, and whether this Mate watches for events (issue 5730).</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Claude Code and no watch when the profile can't be read.</returns>
    public async ValueTask<(AgentId Target, bool Watching)> Settings(CancellationToken cancellationToken)
    {
        if (profile is null)
        {
            return (_claudeCode, false);
        }

        var loaded = await profile.Load(cancellationToken).ConfigureAwait(false);
        if (loaded.IsError)
        {
            return (_claudeCode, false);
        }

        var workflow = loaded.Value.Profile.Workflow;
        return (Allowed(loaded.Value.Profile, MapTarget(workflow?.Agent?.Target)), workflow?.Poll?.ObserveBoardPrs == true);
    }

    /// <summary>Sindri's own words with the owner's general text after them.</summary>
    /// <param name="prompt">Sindri's words.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The instructions, or why the text can't be read.</returns>
    public async ValueTask<Result<string>> Told(string prompt, CancellationToken cancellationToken)
    {
        if (standing is null)
        {
            return prompt;
        }

        var texts = await standing.Read(board: null, cancellationToken).ConfigureAwait(false);
        return texts.IsError ? texts.Error : texts.Value.Appended(prompt);
    }

    // why: the Mate has no other agent to wait for, so one the key leaves out gives way to the first of the order
    private static AgentId Allowed(SindriProfile profile, AgentId target) =>
        AgentUse.Allows(profile, target) ? target : AgentOrder.Agents.Where(a => AgentUse.Allows(profile, a)).Append(target).First();

    private static AgentId MapTarget(AgentId? target) => target?.Value switch
    {
        "antigravity" => AgentId.From("antigravity"),
        "codex" => AgentId.From("codex"),
        _ => _claudeCode,
    };
}
