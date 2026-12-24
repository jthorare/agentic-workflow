namespace Aw.RemoteLink.Core;

/// <summary>The credential the computer's Sindri gave this phone when it paired. Stored in the keychain; sent only through the forward, only after the install id matched.</summary>
/// <param name="Value">The secret text.</param>
public sealed record DeviceCredential(string Value)
{
    /// <inheritdoc />
    public override string ToString() => "DeviceCredential(hidden)";
}
