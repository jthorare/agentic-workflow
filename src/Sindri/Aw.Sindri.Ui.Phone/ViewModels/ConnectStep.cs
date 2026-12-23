namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One line of the connecting screen.</summary>
/// <param name="Text">Its words.</param>
/// <param name="IsDone">True once it is behind.</param>
/// <param name="IsNow">True while it runs.</param>
internal sealed record ConnectStep(string Text, bool IsDone, bool IsNow);
