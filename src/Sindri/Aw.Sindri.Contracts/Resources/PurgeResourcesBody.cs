namespace Aw.Sindri.Contracts.Resources;

/// <summary>The body of POST /sindri/resources/purge.</summary>
/// <param name="Owner">The owner whose resources go.</param>
public sealed record PurgeResourcesBody(string Owner);
