using System.Security.Cryptography;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Infrastructure.Remote;

/// <summary>The operating system's CSPRNG behind <see cref="IRemoteEntropy"/>.</summary>
internal sealed class CryptoRemoteEntropy : IRemoteEntropy
{
    public byte[] Bytes(int count) => RandomNumberGenerator.GetBytes(count);
}
