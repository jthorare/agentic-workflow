namespace Aw.Sindri.Ui.Phone.Http;

/// <summary>What a computer says after it stored the address. An older Sindri says nothing.</summary>
internal sealed record PushStoredWire(bool? CanSend = null);
