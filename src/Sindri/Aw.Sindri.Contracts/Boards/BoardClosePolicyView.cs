namespace Aw.Sindri.Contracts.Boards;

/// <summary>The evidence a board requires before it can close.</summary>
/// <param name="RequireSweeps">It needs its sweeps.</param>
/// <param name="RequireLiveAppPack">It needs a pack from the live app.</param>
public sealed record BoardClosePolicyView(bool RequireSweeps = false, bool RequireLiveAppPack = false);
