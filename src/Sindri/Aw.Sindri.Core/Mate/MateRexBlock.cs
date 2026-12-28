namespace Aw.Sindri.Core.Mate;

/// <summary>The live Rex session and terminal block hosting the Centralized Mate when Rex is running.</summary>
/// <param name="Session">The Rex session id (e.g. 'session:...').</param>
/// <param name="Block">The placed terminal block id (e.g. 'block:...').</param>
public sealed record MateRexBlock(string Session, string Block);
