namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The session a terminal shows.</summary>
/// <param name="Provider">The agent.</param>
/// <param name="Id">The session's id.</param>
internal sealed record WallTarget(string Provider, string Id);
