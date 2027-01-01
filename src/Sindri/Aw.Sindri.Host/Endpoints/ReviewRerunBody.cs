namespace Aw.Sindri.Host.Endpoints;

/// <summary>The body of POST /sindri/reviews/{owner}/{repo}/{number}/rerun-checks.</summary>
/// <param name="Head">The commit whose failed checks run again.</param>
internal sealed record ReviewRerunBody(string Head);
