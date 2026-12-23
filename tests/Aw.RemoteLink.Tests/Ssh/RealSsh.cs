namespace Aw.RemoteLink.Tests.Ssh;

/// <summary>The tests that run a real ssh server go one after the other: some count this process's threads and sockets.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class RealSsh
{
    /// <summary>The collection's name.</summary>
    public const string Name = "real ssh";
}
