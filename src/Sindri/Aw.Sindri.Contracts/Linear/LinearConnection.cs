namespace Aw.Sindri.Contracts.Linear;

/// <summary>GET /sindri/linear/connection (Linear hub 1b contract §4a): Settings, Connections, Linear. A person or an agent session.</summary>
/// <param name="Read">The read key.</param>
/// <param name="Write">The write key.</param>
/// <param name="Teams">The profile's teams.</param>
public sealed record LinearConnection(LinearKeyState Read, LinearKeyState Write, IReadOnlyList<LinearTeam> Teams);
