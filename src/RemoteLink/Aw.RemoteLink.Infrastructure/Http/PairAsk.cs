namespace Aw.RemoteLink.Infrastructure.Http;

/// <summary>The body of 'POST /app/pair'.</summary>
/// <param name="Code">The pair code.</param>
/// <param name="Name">What this phone is called.</param>
internal sealed record PairAsk(string Code, string Name)
{
    /// <inheritdoc />
    public override string ToString() => "PairAsk(hidden)";
}
