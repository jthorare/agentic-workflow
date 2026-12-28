namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>One thing the owner may do with a decision, as a button.</summary>
/// <param name="Action">accept, choose, clarify or defer.</param>
/// <param name="Option">The served option it picks, or null.</param>
/// <param name="Label">The button's words.</param>
/// <param name="Effect">What it would do, as served and made safe to draw.</param>
/// <param name="NeedsText">True when the owner's words go with it.</param>
internal sealed record DecisionMove(string Action, string? Option, string Label, string Effect, bool NeedsText);
