namespace Aw.Sindri.Core.Profile;

/// <summary>The keys of the listed repos.</summary>
public static partial class ProfileDiff
{
    private static IEnumerable<(string Key, string Value)> Repos(IReadOnlyList<RepoEntry>? repos)
    {
        foreach (var repo in repos ?? [])
        {
            yield return ($"repos.{repo.Name}", repo.Path);
            foreach (var entry in RepoWorkflow($"repos.{repo.Name}.workflow", repo).Concat(IndexKeys($"repos.{repo.Name}.index", repo.Index)))
            {
                yield return entry;
            }
        }
    }

    private static IEnumerable<(string Key, string Value)> RepoWorkflow(string prefix, RepoEntry repo)
    {
        if (repo.Workflow?.Judge?.Providers is { } providers)
        {
            yield return ($"{prefix}.judge.providers", string.Join(", ", providers));
        }

        if (repo.Workflow?.Judge?.Parallel is { } parallel)
        {
            yield return ($"{prefix}.judge.parallel", parallel.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        if (repo.Workflow?.AgentRules is { } rules)
        {
            yield return ($"{prefix}.agentRules", rules);
        }
    }
}
