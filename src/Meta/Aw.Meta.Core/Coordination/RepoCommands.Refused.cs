using System.Globalization;
using Aw.Kernel;
using Aw.Meta.Core.Github;

namespace Aw.Meta.Core.Coordination;

// Which failed checks never ran.
public sealed partial class RepoCommands
{
    /// <summary>The names of the head's failed checks that GitHub refused to start (quota or billing): each failed check run's annotations are read.</summary>
    /// <param name="repo">The repository directory.</param>
    /// <param name="head">The head commit.</param>
    /// <returns>The names, or AW-META-012.</returns>
    public async ValueTask<Result<IReadOnlySet<string>>> NotStarted(string repo, string head)
    {
        var json = await Gh(repo, "api", "repos/{owner}/{repo}/commits/" + head + "/check-runs?per_page=100").ConfigureAwait(false);
        if (json.IsError || GhJson.FailedCheckRuns(json.Value) is not { } failed)
        {
            return json.IsError ? json.Error : Unexpected("gh api check-runs");
        }

        var refused = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (id, name) in failed)
        {
            var notes = await Gh(repo, "api", "repos/{owner}/{repo}/check-runs/" + id.ToString(CultureInfo.InvariantCulture) + "/annotations").ConfigureAwait(false);
            if (notes.IsError)
            {
                return notes.Error;
            }

            if (GhJson.SaysNotStarted(notes.Value))
            {
                _ = refused.Add(name);
            }
        }

        return refused;
    }
}
