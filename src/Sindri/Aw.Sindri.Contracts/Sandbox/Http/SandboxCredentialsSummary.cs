namespace Aw.Sindri.Contracts.Sandbox.Http;

/// <summary>The credentials in a session besides the model login.</summary>
/// <param name="Github">None, the agent App token, or the profile token.</param>
public sealed record SandboxCredentialsSummary(GithubCredentials Github);
