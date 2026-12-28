namespace Aw.Sindri.Features.AttachArtifact;

/// <summary>One file the CLI read from disk, base64 on the wire.</summary>
/// <param name="Name">The file name; its extension (png, svg, html) names the kind.</param>
/// <param name="ContentBase64">The bytes, base64.</param>
public sealed record AttachedFile(string Name, string ContentBase64);
