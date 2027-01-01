namespace Aw.Forge.Core.Pulls;

/// <summary>What a re-run of failed checks did.</summary>
/// <param name="Taken">The failed checks the forge took.</param>
/// <param name="Refused">The failed checks it did not take, each with the forge's reason.</param>
public sealed record CheckRerun(int Taken, IReadOnlyList<RefusedCheck> Refused);
