using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Tests.StartSession;

internal sealed class FakeStartChecks : IStartChecks
{
    public HashSet<string> Folders { get; } = new(StringComparer.Ordinal);

    public bool Installed { get; set; } = true;

    public bool SignedIn { get; set; } = true;

    /// <summary>The ids of agents that are not installed, whatever <see cref="Installed"/> says.</summary>
    public HashSet<string> NotInstalled { get; } = new(StringComparer.Ordinal);

    /// <summary>The ids of agents that are not signed in, whatever <see cref="SignedIn"/> says.</summary>
    public HashSet<string> NotSignedIn { get; } = new(StringComparer.Ordinal);

    public ValueTask<AgentReadiness> Agent(AgentEntry agent, CancellationToken cancellationToken) =>
        ValueTask.FromResult(new AgentReadiness(Installed && !NotInstalled.Contains(agent.Id.Value), SignedIn && !NotSignedIn.Contains(agent.Id.Value), agent.Bin + " login"));

    public bool FolderExists(string path) => Folders.Contains(path);
}
