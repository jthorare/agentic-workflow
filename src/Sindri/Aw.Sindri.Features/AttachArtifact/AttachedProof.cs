namespace Aw.Sindri.Features.AttachArtifact;

/// <summary>One proof as the comment lists it.</summary>
/// <param name="Name">The file name as sanitized.</param>
/// <param name="Kind">png, svg or html.</param>
/// <param name="Size">The sanitized size in bytes.</param>
/// <param name="Sha256">The SHA-256 of the sanitized bytes.</param>
/// <param name="Inlined">Whether the comment embeds the content as a code block.</param>
public sealed record AttachedProof(string Name, string Kind, int Size, string Sha256, bool Inlined);
