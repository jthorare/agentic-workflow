using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.PublicText;
using Aw.Sindri.Infrastructure.Workflow;

namespace Aw.Sindri.Infrastructure.PublicText;

internal sealed class GitPublicRepository : IPublicRepository
{
    internal const string Slug = "jthorare/agentic-workflow";

    public async ValueTask<Result<PublicCorpus>> Main(string directory, CancellationToken cancellationToken)
    {
        // why: a work clone would make every work word a word main uses, so only the main of a remote that is this repo counts
        var remotes = await GitProcess.Run(directory, ["remote", "-v"], cancellationToken).ConfigureAwait(false);
        var mains = remotes.Exit == 0 ? PublicMains(remotes.Output) : [];
        if (mains.Count == 0)
        {
            return SindriErrors.PublicCheckImpossible.With($"run it in a clone of {Slug}, or name one with --repo");
        }

        foreach (var main in mains)
        {
            var lines = await GitProcess.Run(directory, ["--no-replace-objects", "grep", "-I", "-h", "-e", string.Empty, main, "--"], cancellationToken, budget: TimeSpan.FromMinutes(2)).ConfigureAwait(false);
            var names = await GitProcess.Run(directory, ["--no-replace-objects", "ls-tree", "-r", "--name-only", main], cancellationToken).ConfigureAwait(false);
            if (lines.Exit == 0 && names.Exit == 0)
            {
                // why: a text may name a commit of this clone by its sha, which is no private id
                var commits = await GitProcess.Run(directory, ["rev-list", "--all"], cancellationToken).ConfigureAwait(false);
                return PublicCorpus.From(lines.Output.Split('\n').Concat(names.Output.Split('\n')).Concat(commits.Output.Split('\n')));
            }
        }

        return SindriErrors.PublicCheckImpossible.With("the clone has no main of this repo to compare with (fix: git fetch origin)");
    }

    // 'name<tab>url (fetch)': what was fetched from a remote comes from its fetch address
    private static List<string> PublicMains(string remotes) =>
    [
        .. remotes.Split('\n')
            .Select(static line => line.TrimEnd().Split(['\t', ' ']))
            .Where(static words => words is [_, var url, "(fetch)"] && IsPublic(url))
            .Select(static words => $"refs/remotes/{words[0]}/main"),
    ];

    internal static bool IsPublic(string? url) => url is not null
        && url.TrimEnd('/') is var bare && (bare.EndsWith(".git", StringComparison.Ordinal) ? bare[..^4] : bare) is var repo
        && (string.Equals(repo, "https://github.com/" + Slug, StringComparison.OrdinalIgnoreCase)
            || string.Equals(repo, "git@github.com:" + Slug, StringComparison.OrdinalIgnoreCase)
            || string.Equals(repo, "ssh://git@github.com/" + Slug, StringComparison.OrdinalIgnoreCase));
}
