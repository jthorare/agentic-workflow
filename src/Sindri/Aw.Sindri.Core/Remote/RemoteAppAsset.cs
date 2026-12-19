namespace Aw.Sindri.Core.Remote;

/// <summary>One file of the remote page.</summary>
/// <param name="ContentType">Its media type, with the charset for text.</param>
/// <param name="Body">Its bytes.</param>
public sealed record RemoteAppAsset(string ContentType, ReadOnlyMemory<byte> Body);
