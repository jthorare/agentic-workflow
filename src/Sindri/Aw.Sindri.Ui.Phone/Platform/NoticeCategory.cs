namespace Aw.Sindri.Ui.Phone.Platform;

/// <summary>One kind of notification as iOS knows it: its buttons, and the words it shows while previews are hidden.</summary>
/// <param name="Id">The name Sindri puts in the notification.</param>
/// <param name="Actions">Its buttons.</param>
public sealed record NoticeCategory(string Id, IReadOnlyList<NoticeAction> Actions)
{
    /// <summary>Gets what stands in place of the text while the phone hides previews.</summary>
    public string HiddenText { get; } = "Work waiting in Sindri";
}
