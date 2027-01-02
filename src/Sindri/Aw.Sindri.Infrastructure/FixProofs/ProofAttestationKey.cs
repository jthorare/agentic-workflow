using System.Security.Cryptography;
using System.Text;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Infrastructure.FixProofs;

/// <summary>Signs the packs this process made. The key is random, lives in memory only and dies with the process, so a pack that another program of the same user wrote has no signature that holds.</summary>
internal sealed class ProofAttestationKey
{
    private readonly byte[] _key = RandomNumberGenerator.GetBytes(32);

    /// <summary>Signs one pack for one card, commit and run.</summary>
    internal byte[] Sign(BoardCardId card, string head, string digest, string run) => HMACSHA256.HashData(_key, Claim(card, head, digest, run));

    /// <summary>Whether the signature is this process's own for exactly these values.</summary>
    internal bool Holds(ReadOnlySpan<byte> signature, BoardCardId card, string head, string digest, string run) =>
        CryptographicOperations.FixedTimeEquals(signature, Sign(card, head, digest, run));

    // why a line each: no value holds a line break, so two different claims never read the same
    private static byte[] Claim(BoardCardId card, string head, string digest, string run) => Encoding.UTF8.GetBytes($"{card.Value}\n{head}\n{digest}\n{run}");
}
