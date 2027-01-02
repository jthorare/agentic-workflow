namespace Aw.Sindri.Ui.Phone.Snapshots;

/// <summary>The words of one row of Needs You.</summary>
/// <param name="Id">Which row of Sindri's it is.</param>
/// <param name="Title">What it is about.</param>
/// <param name="Reason">Why it waits.</param>
/// <param name="Question">What is asked, or null.</param>
internal sealed record KeptRow(string Id, string Title, string Reason, string? Question);
