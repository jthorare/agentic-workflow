using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>What a resume of a step's agent did, and what the run's card is to link.</summary>
/// <param name="Launched">The launch's outcome.</param>
/// <param name="OnCard">The agent for the card; null when no session started.</param>
internal sealed record AgentResumed(AgentLaunched Launched, CardAgentStart? OnCard);
