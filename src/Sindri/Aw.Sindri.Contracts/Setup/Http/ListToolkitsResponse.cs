namespace Aw.Sindri.Contracts.Setup.Http;

/// <summary>The toolkits, sorted by name.</summary>
/// <param name="Toolkits">The toolkits.</param>
public sealed record ListToolkitsResponse(IReadOnlyList<Toolkit> Toolkits);
