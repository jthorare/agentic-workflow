using System.Security.Cryptography;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Storage;
using Foundation;
using ObjCRuntime;
using Security;

namespace Aw.Sindri.Ui.iOS.Host.Adapters;

/// <summary>A P-256 key in the phone's security chip. It signs; nothing can read it, this app included.</summary>
/// <param name="key">The private key's handle.</param>
internal sealed class EnclaveKey(SecKey key) : IKeySigner
{
    private const int Bits = 256;

    /// <inheritdoc />
    public string Algorithm => EnclaveWire.Algorithm;

    /// <inheritdoc />
    public ReadOnlyMemory<byte> PublicBlob { get; } = Public(key);

    /// <inheritdoc />
    public byte[] Sign(ReadOnlySpan<byte> data)
    {
        using var message = NSData.FromArray(data.ToArray());
        using var signature = key.CreateSignature(SecKeyAlgorithm.EcdsaSignatureMessageX962Sha256, message, out var error);
        using var reason = error;
        return signature is null ? throw Failed("sign", error) : EnclaveWire.RawSignature(signature.ToArray());
    }

    /// <summary>Makes a new key that stays on this phone. The simulator has no chip, so there the keychain holds it.</summary>
    /// <param name="tag">The name the keychain finds it by.</param>
    /// <returns>The key.</returns>
    internal static SecKey Make(NSData tag)
    {
        using var access = new SecAccessControl(SecAccessible.WhenUnlockedThisDeviceOnly, SecAccessControlCreateFlags.PrivateKeyUsage);
        var onChip = Runtime.Arch == Arch.DEVICE;
        var ask = new SecKeyGenerationParameters
        {
            KeyType = SecKeyType.ECSecPrimeRandom,
            KeySizeInBits = Bits,
            PrivateKeyAttrs = onChip
                ? new SecKeyParameters { IsPermanent = true, ApplicationTag = tag, AccessControl = access }
                : new SecKeyParameters { IsPermanent = true, ApplicationTag = tag },
        };
        if (onChip)
        {
            ask.TokenID = SecTokenID.SecureEnclave;
        }

        var made = SecKey.CreateRandomKey(ask, out var error);
        using var reason = error;
        return made ?? throw Failed("make", error);
    }

    private static byte[] Public(SecKey key)
    {
        using var half = key.GetPublicKey() ?? throw Failed("read the public half of", error: null);
        using var point = half.GetExternalRepresentation(out var error);
        using var reason = error;
        return point is null ? throw Failed("read the public half of", error) : EnclaveWire.PublicBlob(point.ToArray());
    }

    private static CryptographicException Failed(string verb, NSError? error) => new($"the phone couldn't {verb} its key: {error?.LocalizedDescription ?? "no reason given"}");
}
