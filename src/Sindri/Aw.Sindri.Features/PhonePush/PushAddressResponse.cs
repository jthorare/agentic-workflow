namespace Aw.Sindri.Features.PhonePush;

/// <summary>Whether the calling device gets notifications now. The route answers 204 and sends nothing of it.</summary>
/// <param name="Notifications">True after an address was stored.</param>
internal sealed record PushAddressResponse(bool Notifications);
