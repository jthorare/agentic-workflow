namespace Aw.Sindri.Contracts.Linear.Http;

/// <summary>The body of POST /sindri/linear/projects/{project}/updates; the project comes from the route.</summary>
/// <param name="ClientId">The caller's uuid; a retry sends the same one.</param>
/// <param name="Health">'onTrack', 'atRisk' or 'offTrack'.</param>
/// <param name="Body">The update as markdown.</param>
public sealed record PostLinearProjectUpdateBody(string ClientId, string Health, string Body);
