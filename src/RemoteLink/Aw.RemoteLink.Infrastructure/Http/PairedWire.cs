namespace Aw.RemoteLink.Infrastructure.Http;

/// <summary>The answer of 'POST /app/pair'.</summary>
/// <param name="DeviceId">The device id.</param>
/// <param name="Token">The credential.</param>
internal sealed record PairedWire(string? DeviceId = null, string? Token = null)
{
    /// <inheritdoc />
    public override string ToString() => "PairedWire(hidden)";
}
