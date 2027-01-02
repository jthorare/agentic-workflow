namespace Aw.Sindri.Ui.Phone.Platform;

/// <summary>A button on a notification. iOS asks for the phone's owner before every one of them.</summary>
/// <param name="Id">What iOS says was tapped.</param>
/// <param name="Title">Its words.</param>
/// <param name="TakesText">True for a typed reply, which is sent without opening the app. False opens the app.</param>
public sealed record NoticeAction(string Id, string Title, bool TakesText);
