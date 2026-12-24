using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Infrastructure.OpenSsh;

/// <summary>A signer with no key. Its empty public half makes no 'authorized_keys' line, so adding or removing a key on the other computer fails before anything runs there.</summary>
internal sealed class NoKey : IKeySigner
{
    internal static readonly NoKey Instance = new();

    private NoKey()
    {
    }

    public string Algorithm => "none";

    public ReadOnlyMemory<byte> PublicBlob => ReadOnlyMemory<byte>.Empty;

    public byte[] Sign(ReadOnlySpan<byte> data) => throw new InvalidOperationException("the ssh program signs in with its own keys");
}
