namespace Aw.Sindri.Infrastructure.PhonePush;

/// <summary>The owner's signing key and what Apple knows it by.</summary>
/// <param name="KeyId">Apple's id of the key.</param>
/// <param name="TeamId">The developer team.</param>
/// <param name="Topic">The app's bundle id.</param>
/// <param name="Pem">The private key.</param>
internal sealed record ApplePushKey(string KeyId, string TeamId, string Topic, string Pem)
{
    // why: a record prints every member
    public override string ToString() => "Apple push key " + KeyId;
}
