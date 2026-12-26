using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Boards;

/// <summary>What the run join reads beside the views.</summary>
/// <param name="Progress">Loads node runs, workflow specs and live launch heartbeats, when wired.</param>
/// <param name="Scan">The session collector's latest pass, which names a launched agent's session.</param>
internal sealed record CardRunSources(CardRunProgressReader? Progress, SessionSnapshot? Scan);
