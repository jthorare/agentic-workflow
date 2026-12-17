namespace Aw.Sindri.Core.Sandbox.Plan;

/// <summary>
/// The inner policy's push and GitHub rules (issue 5387). A Step with the agent App token that may write its worktree can push and open a pull request; every other session is denied both.
/// The sandbox's pre-push hook limits that push to the run branch and scans it, so the rules deny skipping the hook.
/// </summary>
internal static class PushRules
{
    private static readonly string[] _denied = ["git push:*", "gh:*"];

    // why: no 'gh api' here. It can merge, and a pattern can't tell a read or a thread reply from a merge.
    private static readonly string[] _pushAllows =
    [
        "git push origin:*", "gh pr create:*", "gh pr view:*", "gh pr list:*", "gh pr diff:*", "gh pr checks:*", "gh pr comment:*", "gh repo view:*",
    ];

    // why: the allow list alone doesn't stop these. The kept rtk-rewrite hook answers 'allow' to a whole command line that starts with 'git status' or 'git push', and only a deny rule beats that answer.
    // why: they end in ' *', not ':*', so DenyRuleExpansion adds no '*gh issue*' form, which would also deny a commit message with 'high issue' in it.
    private static readonly string[] _pushDenies =
    [
        "git*push*--no-veri*",   // git takes any unambiguous start of '--no-verify'; 'git -C <dir> push' too
        "gh pr -*",              // a flag before the subcommand would hide it from the rules below
        "gh pr close *", "gh pr edit *", "gh pr lock *", "gh pr merge *", "gh pr ready *", "gh pr reopen *", "gh pr revert *", "gh pr review *", "gh pr unlock *", "gh pr update-branch *",
        "gh repo -*",
        "gh repo archive *", "gh repo autolink *", "gh repo create *", "gh repo delete *", "gh repo deploy-key *", "gh repo edit *", "gh repo fork *", "gh repo rename *", "gh repo sync *", "gh repo unarchive *",
        "gh agent-task *", "gh alias *", "gh api *", "gh auth *", "gh cache *", "gh codespace *", "gh config *", "gh copilot *", "gh discussion *", "gh extension *", "gh gist *", "gh gpg-key *", "gh issue *",
        "gh label *", "gh project *", "gh release *", "gh run *", "gh secret *", "gh skill *", "gh ssh-key *", "gh variable *", "gh workflow *",
    ];

    /// <summary>The Bash patterns the session is denied for pushes and GitHub.</summary>
    /// <param name="c">The plan's context.</param>
    /// <returns>The patterns, before the rewritten forms are added.</returns>
    internal static string[] Denies(PlanContext c) => MayPush(c) ? _pushDenies : _denied;

    /// <summary>The Bash rules a Step that may push gets on top of its own list, with the form a kept rewriting hook turns each into; empty for every other session.</summary>
    /// <param name="c">The plan's context.</param>
    /// <param name="hooks">The session's hooks.</param>
    /// <returns>The allow rules.</returns>
    internal static IEnumerable<InnerRule> Allows(PlanContext c, PlanHooks hooks) =>
        MayPush(c)
            ? _pushAllows.Concat(DenyRuleExpansion.RewritePrefixes(hooks).SelectMany(static prefix => _pushAllows.Select(p => prefix + p))).Select(static p => new InnerRule(InnerRuleEffect.Allow, "Bash", p))
            : [];

    // why: the credential is already None for an attended session, an unapproved ask and a skill that never pushes (GithubCredentialResolver); a Step that can't write its worktree has nothing to push.
    private static bool MayPush(PlanContext c) => c is { Github: GithubCredentials.AgentApp, WriteScope: true };
}
