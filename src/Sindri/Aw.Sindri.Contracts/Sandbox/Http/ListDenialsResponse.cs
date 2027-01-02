namespace Aw.Sindri.Contracts.Sandbox.Http;

/// <summary>The counters, one per launch, newest first.</summary>
/// <param name="Launches">The denial files.</param>
public sealed record ListDenialsResponse(IReadOnlyList<DenialFile> Launches);
