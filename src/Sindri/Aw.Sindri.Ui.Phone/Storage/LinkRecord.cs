namespace Aw.Sindri.Ui.Phone.Storage;

/// <summary>What the keychain holds for one computer: the trusted host key, the device credential and the install it belongs to.</summary>
internal sealed record LinkRecord(string? PinType, string? PinSha256, string? Credential, string? Install, string? Device, int Version = 1);
