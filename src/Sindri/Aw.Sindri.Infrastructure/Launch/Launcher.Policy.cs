using Aw.Kernel;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>A Step's policy file (the part of <see cref="Launcher"/> that writes the file the entry's policy form reads).</summary>
internal sealed partial class Launcher
{
    /// <summary>The policy file the entry's form needs, written for this launch; null when the form has none. A cursor-config Step is refused when the worktree already has the repo's own .cursor/cli.json or one a live launch wrote; a dead launch's is replaced.</summary>
    private async ValueTask<Result<string?>> PolicyFile(AgentEntry entry, LaunchId launch, string workDir, StepPolicy policy, CancellationToken cancellationToken) => entry.PolicyForm switch
    {
        PolicyForm.ClaudeSettingsFile => Results.Success<string?>(Hooked(launch, policy)),
        PolicyForm.CursorConfig => await CursorFile(launch, workDir, policy, cancellationToken).ConfigureAwait(false),
        PolicyForm.CodexOverrides when policy.TurnMarkers => await CodexTurnHooks.Write(workDir, cancellationToken).ConfigureAwait(false),   // a skill Step's turn hooks: Codex reads them from the worktree's .codex/hooks.json
        PolicyForm.Antigravity or PolicyForm.None or PolicyForm.CodexOverrides => Results.Success<string?>(value: null),
        _ => Results.Success<string?>(value: null),
    };

    // why: a person's resumed session and a card's first agent must report their turns, or a waiting message is typed in the middle of one (issues 6682, 6086)
    private string[] PersonsHooks(LaunchRequest request, AgentEntry entry)
    {
        if (!request.Attended || entry.PolicyForm != PolicyForm.ClaudeSettingsFile)
        {
            return [];
        }

        if (request.Mode != LaunchMode.Resume && request.Opening is null)
        {
            return StartHook(request.Launch);
        }

        var path = StepPolicyFile.WritePersons(parts.Options.PolicyDirectory, request.Launch);
        StepPolicyFile.NoteHooks(parts.Options.PolicyDirectory, request.Launch);
        StepPolicyFile.NoteStartHook(parts.Options.PolicyDirectory, request.Launch);
        return ["--settings", path];
    }

    // why: Sindri types only to an agent that has started; the hook that says so may never keep the session from starting
    private string[] StartHook(LaunchId launch)
    {
        try
        {
            StepPolicyFile.NoteStartHook(parts.Options.PolicyDirectory, launch);   // first: without the file the agent is still waited for
            return ["--settings", StepPolicyFile.WriteStart(parts.Options.PolicyDirectory, launch)];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];   // boundary: the session starts without the hook, and nothing is typed into it before another report
        }
    }

    // why: the settings file holds the turn hooks, and the note outlives it, so an ended session still counts as one that reports its turns
    private string Hooked(LaunchId launch, StepPolicy policy)
    {
        var path = StepPolicyFile.Write(parts.Options.PolicyDirectory, launch, policy);
        StepPolicyFile.NoteHooks(parts.Options.PolicyDirectory, launch);
        StepPolicyFile.NoteStartHook(parts.Options.PolicyDirectory, launch);
        return path;
    }

    // The config goes into the checkout, so it is git-excluded first (the same local 'info/exclude' mechanism as the Step's fact files) and the Step's 'git add' never commits it.
    private async ValueTask<Result<string?>> CursorFile(LaunchId launch, string workDir, StepPolicy policy, CancellationToken cancellationToken)
    {
        if (await StepFactWriter.Excluded(workDir, [".cursor/cli.json"], cancellationToken).ConfigureAwait(false) is { } excluded)
        {
            return excluded;
        }

        var path = CursorPolicyFile.PathIn(workDir);
        var holder = CursorPolicyFile.Holder(parts.Options.PolicyDirectory, path);
        var holderLive = holder is { } h && await parts.IsLive(h, cancellationToken).ConfigureAwait(false);   // the same test the sweep uses: the launch's view row is live
        var written = CursorPolicyFile.Write(parts.Options.PolicyDirectory, launch, workDir, policy, id => holderLive && id == holder);
        return written.IsError ? written.Error : Results.Success<string?>(written.Value);
    }
}
