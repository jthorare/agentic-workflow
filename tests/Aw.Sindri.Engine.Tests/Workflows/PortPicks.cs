namespace Aw.Sindri.Tests.Workflows;

/// <summary>The port picker of a start whose frontend port (each attempt's first pick) is one another listener holds.</summary>
internal sealed class PortPicks(int rival, Func<int> freePort)
{
    /// <summary>How many times the server asked for a port.</summary>
    public int Picked { get; private set; }

    public int Pick() => ++Picked % 3 == 1 ? rival : freePort();
}
