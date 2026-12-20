namespace Aw.Sindri.Core.Tunnel;

/// <summary>A pair code the host minted over ssh. It lives in memory between that ssh call and the exchange: never argv, a log line or a screen.</summary>
/// <param name="Value">The code.</param>
public sealed record PairCode(string Value)
{
    /// <inheritdoc />
    public override string ToString() => "PairCode(hidden)";
}
