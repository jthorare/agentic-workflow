namespace Aw.Sindri.Ui.Api.Home;

/// <summary>What one action on a decision would do.</summary>
internal sealed record HomeAskEffectView(string Action, string? Option, string Effect);
