namespace Aw.Sindri.Core.Remote;

/// <summary>The randomness port for pair codes and device tokens: the operating system's CSPRNG in production, a sequence in tests.</summary>
public interface IRemoteEntropy
{
    /// <summary>Fresh random bytes.</summary>
    /// <param name="count">How many.</param>
    /// <returns>The bytes.</returns>
    public byte[] Bytes(int count);
}
