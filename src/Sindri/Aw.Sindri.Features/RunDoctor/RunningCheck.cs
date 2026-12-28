namespace Aw.Sindri.Features.RunDoctor;

/// <summary>A doctor check that has started and not ended.</summary>
/// <param name="Name">The check, as a person reads it.</param>
/// <param name="For">How long it has run so far.</param>
internal sealed record RunningCheck(string Name, TimeSpan For);
