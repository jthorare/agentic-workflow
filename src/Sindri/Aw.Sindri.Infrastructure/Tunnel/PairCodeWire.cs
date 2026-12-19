namespace Aw.Sindri.Infrastructure.Tunnel;

/// <summary>The part of the host's 'sindri remote pair --json' this build reads.</summary>
/// <param name="Code">The pair code.</param>
internal sealed record PairCodeWire(string Code);
