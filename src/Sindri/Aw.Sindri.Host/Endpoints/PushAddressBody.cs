using Aw.Sindri.Core.PhonePush;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>The body of PUT /app/push.</summary>
/// <param name="Token">Apple's device token, as hex.</param>
/// <param name="Environment">'sandbox' or 'production'.</param>
/// <param name="Categories">Only the switches to change.</param>
internal sealed record PushAddressBody(string? Token, string? Environment, PushCategoryChanges? Categories = null)
{
    /// <summary>The token names one phone, so the record never writes it out.</summary>
    /// <returns>The name of the body.</returns>
    public override string ToString() => nameof(PushAddressBody);
}
