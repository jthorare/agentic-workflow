namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>One column <see cref="RexWallArgv.SplitRight"/> adds.</summary>
internal sealed record RexColumn(string Session, string? Anchor, int RatioPercent, string Cwd, string Label);
