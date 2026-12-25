namespace Aw.Sindri.Host.Endpoints;

/// <summary>The body of POST /sindri/reviews/{owner}/{repo}/{number}/rerun (issue 3099); the PR comes from the route.</summary>
/// <param name="Head">The head sha on the screen.</param>
internal sealed record ReviewRerunBody(string Head);
