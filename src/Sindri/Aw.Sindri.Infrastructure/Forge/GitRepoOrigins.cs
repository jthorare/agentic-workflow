using System.Collections.Concurrent;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Forge;

/// <summary><see cref="IRepoOrigins"/> from 'git -C path remote get-url origin', read as <see cref="GitForgeRepos.Parse"/> reads it.</summary>
/// <param name="runner">Runs git.</param>
/// <param name="clock">Ages the answers: the Wall asks on every session event.</param>
internal sealed class GitRepoOrigins(IToolRunner runner, TimeProvider clock) : IRepoOrigins
{
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(15);

    private static readonly TimeSpan _fresh = TimeSpan.FromMinutes(1);
    private readonly ConcurrentDictionary<string, (PullRepo? Repo, DateTimeOffset At)> _read = new(StringComparer.Ordinal);

    public PullRepo? Of(string path)
    {
        var now = clock.GetUtcNow();
        if (_read.TryGetValue(path, out var known) && now - known.At < _fresh)
        {
            return known.Repo;
        }

        var repo = Read(path);
        _read[path] = (repo, now);
        return repo;
    }

    private PullRepo? Read(string path)
    {
        var run = runner.Run("git", ["-C", path, "remote", "get-url", "origin"], _timeout);
        return run.Outcome == ToolOutcome.Exited && run.ExitCode == 0 ? GitForgeRepos.Parse(run.Output.Trim()) : null;
    }
}
