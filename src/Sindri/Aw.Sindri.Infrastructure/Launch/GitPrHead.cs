using System.Globalization;
using Aw.Kernel;
using Aw.Redaction;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Workflow;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary><see cref="IPrHead"/> over git: 'ls-remote' of 'refs/pull/N/head', and a fetch plus 'merge-base' only when the head moved past the commit. It writes no ref and no FETCH_HEAD.</summary>
internal sealed class GitPrHead : IPrHead
{
    public async ValueTask<Result<PrHeadState>> Read(string repoPath, int number, string commit, CancellationToken cancellationToken)
    {
        var name = string.Create(CultureInfo.InvariantCulture, $"refs/pull/{number}/head");
        var listed = await GitProcess.Run(repoPath, ["ls-remote", "origin", name], cancellationToken).ConfigureAwait(false);
        var tab = listed.Output.IndexOf('\t', StringComparison.Ordinal);
        if (listed.Exit != 0 || tab <= 0)
        {
            return Unread(name, listed);
        }

        var head = listed.Output[..tab];
        if (string.Equals(head, commit, StringComparison.OrdinalIgnoreCase))
        {
            return new PrHeadState(head, Holds: true);
        }

        var fetched = await GitProcess.Run(repoPath, ["fetch", "--quiet", "--no-tags", "--no-write-fetch-head", "origin", name], cancellationToken).ConfigureAwait(false);
        if (fetched.Exit != 0)
        {
            return Unread(name, fetched);
        }

        var ancestor = await GitProcess.Run(repoPath, ["merge-base", "--is-ancestor", commit, head], cancellationToken).ConfigureAwait(false);
        return new PrHeadState(head, ancestor.Exit == 0);
    }

    private static Error Unread(string name, GitRun run) =>
        SindriErrors.SkillPrFetchFailed.With($"origin's {name} can't be read: {Redactor.Default.Scrub(run.Error.Trim()).Text}");
}
