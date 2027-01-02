namespace Aw.Sindri.Contracts.Sandbox;

/// <summary>The credentials in a session besides the model login.</summary>
/// <param name="Github">'none', 'agent-app' or 'profile-token'.</param>
public sealed record LaunchCredentialsView(string Github);
