namespace Aw.Sindri.Host.Endpoints;

/// <summary>The body of PUT /app/push.</summary>
/// <param name="Token">Apple's device token, as hex.</param>
/// <param name="Environment">'sandbox' or 'production'.</param>
internal sealed record PushAddressBody(string? Token, string? Environment)
{
    /// <summary>The token names one phone, so the record never writes it out.</summary>
    /// <returns>The name of the body.</returns>
    public override string ToString() => nameof(PushAddressBody);
}
