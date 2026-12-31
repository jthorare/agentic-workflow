namespace Aw.Sindri.Core.Boards.Settings;

/// <summary>Evidence a board requires before it can close.</summary>
public sealed record BoardClosePolicy(bool RequireSweeps = false, bool RequireLiveAppPack = false);
