namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>The token one read carries. Only the current generation's token may record a result.</summary>
/// <param name="Key">What it reads.</param>
/// <param name="Generation">The generation it was issued for.</param>
public sealed record RecheckFence(RecheckKey Key, long Generation)
{
    /// <inheritdoc />
    public override string ToString() => "RecheckFence(hidden)";
}
