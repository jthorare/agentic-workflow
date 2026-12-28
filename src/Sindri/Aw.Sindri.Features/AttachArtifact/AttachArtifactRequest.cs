using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.AttachArtifact;

/// <summary>
/// Attach sanitized visual proofs to a pull request as one marker-keyed comment (POST /sindri/artifacts/attach, 'sindri artifact attach'; control plane hardening PR 6).
/// A comment can't embed an uploaded image, so the comment lists each file with its size and SHA-256 and embeds a sanitized SVG or HTML page only as a code block under 60 KB.
/// </summary>
/// <param name="Pr">A pull request number (with <paramref name="Repo"/>) or the pull request's link.</param>
/// <param name="Repo">"owner/name" on github.com, needed when <paramref name="Pr"/> is a number.</param>
/// <param name="Files">The files, at least one.</param>
public sealed record AttachArtifactRequest(string Pr, string? Repo, IReadOnlyList<AttachedFile> Files) : ICommand<AttachArtifactResponse>;
