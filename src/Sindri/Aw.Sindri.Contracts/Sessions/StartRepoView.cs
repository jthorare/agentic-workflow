namespace Aw.Sindri.Contracts.Sessions;

/// <summary>A repo an agent can start in.</summary>
/// <param name="Name">The profile repo's name.</param>
/// <param name="Onboarded">Whether Sindri has finished setting it up.</param>
public sealed record StartRepoView(string Name, bool Onboarded);
