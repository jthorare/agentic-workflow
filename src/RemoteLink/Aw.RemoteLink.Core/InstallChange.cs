namespace Aw.RemoteLink.Core;

/// <summary>Another Sindri answers behind the computer: which install was expected and which one answered. Null when it named none.</summary>
/// <param name="Was">The install the phone paired with, or the one this link was made for.</param>
/// <param name="Now">The install that answers now.</param>
public sealed record InstallChange(InstallId? Was, InstallId? Now)
{
    /// <inheritdoc />
    public override string ToString() =>
        $"another Sindri answers behind this computer than the one this phone paired with (was install {Was?.Value ?? "unknown"}, now install {Now?.Value ?? "unknown"})";
}
