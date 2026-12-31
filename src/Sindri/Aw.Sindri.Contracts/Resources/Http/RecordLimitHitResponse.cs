using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Resources.Http;

/// <summary>The RecordLimitHit response.</summary>
/// <param name="Launch">The launch whose limit was hit.</param>
public sealed record RecordLimitHitResponse(LaunchId Launch);
