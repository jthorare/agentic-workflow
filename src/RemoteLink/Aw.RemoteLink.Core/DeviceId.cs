namespace Aw.RemoteLink.Core;

/// <summary>The id the computer's Sindri gave this phone when it paired. Not a secret.</summary>
/// <param name="Value">The id text.</param>
public sealed record DeviceId(string Value);
