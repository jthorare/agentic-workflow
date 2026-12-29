namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>A send that isn't settled: enough to send the same request again under the same id.</summary>
/// <param name="Id">The request's id.</param>
/// <param name="Text">What was sent.</param>
/// <param name="Target">Under which way the text holds its id.</param>
/// <param name="Meant">Whom it was meant for.</param>
/// <param name="Version">The card's version a reply named, or null for a wake.</param>
/// <param name="Seat">The seat's number a wake named, or null.</param>
internal sealed record KeptCardTry(string Id, string Text, string Target, string Meant, long? Version = null, long? Seat = null);
