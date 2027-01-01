namespace Aw.Sindri.Contracts.Errors;

/// <summary>The part of a refused call's problem answer that a client acts on.</summary>
/// <param name="Title">The code, such as <see cref="SindriErrorCodes.RemoteOff"/>.</param>
public sealed record ProblemWire(string? Title = null);
