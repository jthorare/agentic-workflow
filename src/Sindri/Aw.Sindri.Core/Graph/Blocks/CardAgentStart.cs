using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>A step's agent whose session is up, as its run's card links it.</summary>
/// <param name="Launch">The step's launch.</param>
/// <param name="Agent">The agent it runs.</param>
/// <param name="Checkout">The checkout the step's worktree was made in.</param>
/// <param name="Branch">The branch the worktree is on.</param>
public sealed record CardAgentStart(LaunchId Launch, AgentId Agent, string Checkout, string Branch);
