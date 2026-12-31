namespace Aw.Sindri.Contracts;

/// <summary>GET /sindri/ping.</summary>
/// <param name="Pid">The answering process.</param>
/// <param name="Epoch">The lease epoch it holds (0 when none).</param>
public sealed record PingView(int Pid, long Epoch);
