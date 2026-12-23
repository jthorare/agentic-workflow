namespace Aw.Sindri.Host.Executor;

/// <summary>One stdio worker's connection: the checkout it runs in, the repo that checkout belongs to and its current bearer.</summary>
/// <param name="Directory">The worker's working directory.</param>
/// <param name="Repo">The profile repo the directory belongs to.</param>
internal sealed record ExecutorSession(string Directory, string Repo)
{
    internal string? Bearer { get; set; }

    internal DateTimeOffset Expires { get; set; }
}
