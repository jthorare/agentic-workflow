namespace Aw.Sindri.Core.Launches;

/// <summary>Accumulates provider usage for one proxied response.</summary>
public interface IProxyUsage
{
    /// <summary>Reads the next response chunk.</summary>
    /// <param name="bytes">Response bytes in wire order.</param>
    public void Feed(ReadOnlySpan<byte> bytes);

    /// <summary>Returns the accumulated counts when the response supplied both input and output.</summary>
    /// <returns>Measured tokens, or null when the proxy must use its estimate.</returns>
    public ModelTokens? Finish();
}
