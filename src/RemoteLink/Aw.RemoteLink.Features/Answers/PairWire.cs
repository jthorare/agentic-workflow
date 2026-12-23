namespace Aw.RemoteLink.Features.Answers;

/// <summary>The part of 'sindri remote pair --json' the link reads.</summary>
/// <param name="Code">The one-time pair code.</param>
internal sealed record PairWire(string Code);
