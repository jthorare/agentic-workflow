using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Sessions.Http;

/// <summary>The SessionExit response.</summary>
/// <param name="Launch">The launch whose session ended.</param>
public sealed record SessionExitResponse(LaunchId Launch);
