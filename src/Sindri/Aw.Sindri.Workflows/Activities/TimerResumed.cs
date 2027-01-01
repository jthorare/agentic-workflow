namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>What 'ResumeAgentTimer' gives: the follow-up launch and how it went.</summary>
/// <param name="Launch">The follow-up launch id.</param>
/// <param name="Launched">The launch's outcome.</param>
internal sealed record TimerResumed(string Launch, AgentNodeLaunched Launched);
