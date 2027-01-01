namespace Aw.Sindri.Features.PhonePush;

/// <summary>Whether the calling device gets notifications now.</summary>
/// <param name="Notifications">True after an address was stored.</param>
/// <param name="CanSend">After an address was stored: whether this computer can send to it. Only this goes to the device.</param>
internal sealed record PushAddressResponse(bool Notifications, bool CanSend = false);
