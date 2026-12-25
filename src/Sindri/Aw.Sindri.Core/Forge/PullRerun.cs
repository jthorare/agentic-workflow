namespace Aw.Sindri.Core.Forge;

/// <summary>What a run-again of failed checks got.</summary>
/// <param name="Asked">The failed checks it asked to run again.</param>
/// <param name="Accepted">The ones the forge took.</param>
/// <param name="Refusal">The forge's words for the first it refused; null when it gave none.</param>
/// <param name="StillRunning">True when a refused one belongs to a run that has not ended.</param>
public sealed record PullRerun(int Asked, int Accepted, string? Refusal, bool StillRunning);
