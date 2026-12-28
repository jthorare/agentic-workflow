namespace Aw.Sindri.Ui.Phone.Chat;

/// <summary>What is special about the other side of a chat: the words that name it, and the code its source answers with.</summary>
/// <param name="Box">The message box's hint and name.</param>
/// <param name="Asks">That it waits for an answer only its terminal takes.</param>
/// <param name="Working">That it is working, above the messages; null when the page says so elsewhere.</param>
/// <param name="Waiting">That its chat is on the way.</param>
/// <param name="NoChat">That it has none.</param>
/// <param name="TapAgain">That its conversation changed, so one more tap sends.</param>
/// <param name="Lost">That a message may or may not be there.</param>
/// <param name="LookThere">That the computer can't tell, so the terminal does.</param>
/// <param name="PlaceRefused">The error code of a place in the conversation that can't be read back from.</param>
internal sealed record ChatSubject(
    string Box, string Asks, string? Working, string Waiting, string NoChat, string TapAgain, string Lost, string LookThere, string PlaceRefused);
