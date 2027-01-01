namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Where a voice intent sends the app: the computer, the tab and the item. The intent layer builds it from its response, so the view models never name the Intents namespace.</summary>
/// <param name="ComputerId">The computer to show, when known.</param>
/// <param name="ForegroundReason">Why the app must come to the front, e.g. 'start_agent'.</param>
/// <param name="TargetTab">The tab to open.</param>
/// <param name="TargetId">The board, card or item to select, when known.</param>
internal sealed record IntentTarget(string? ComputerId, string? ForegroundReason, string? TargetTab, string? TargetId);
