using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.PhonePush;

/// <summary>A paired device gives the address Apple reaches it at (PUT /app/push on the remote port). It names no device: it is the caller's own.</summary>
/// <param name="Token">Apple's device token, as hex.</param>
/// <param name="Environment">Which of Apple's services made it: 'sandbox' or 'production'.</param>
internal sealed record SetPushAddressRequest(string? Token, string? Environment) : ICommand<PushAddressResponse>
{
    /// <summary>The token names one phone, so the record never writes it out.</summary>
    /// <returns>The name of the request.</returns>
    public override string ToString() => nameof(SetPushAddressRequest);
}
