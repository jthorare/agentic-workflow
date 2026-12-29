using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Tests.StartSession;

internal sealed class FakeStartChecks : IStartChecks
{
    public HashSet<string> Folders { get; } = new(StringComparer.Ordinal);

    public bool Installed { get; set; } = true;

    public bool SignedIn { get; set; } = true;

    /// <summary>The agents that are not signed in while <see cref="SignedIn"/> is true for the others.</summary>
    public HashSet<string> SignedOut { get; } = new(StringComparer.Ordinal);

    public ValueTask<AgentReadiness> Agent(AgentEntry agent, CancellationToken cancellationToken) =>
        ValueTask.FromResult(new AgentReadiness(Installed, SignedIn && !SignedOut.Contains(agent.Id.Value), agent.Bin + " login"));

    public bool FolderExists(string path) => Folders.Contains(path);
}
