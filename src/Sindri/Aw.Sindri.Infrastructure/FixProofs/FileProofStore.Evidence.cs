using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Infrastructure.FixProofs;

internal sealed partial class FileProofStore
{
    public IReadOnlyList<ProofEvidence> Evidence(FixProof proof)
    {
        ArgumentNullException.ThrowIfNull(proof);
        return [.. proof.Outcomes.Select(static o => o.EvidenceRef).Distinct(StringComparer.Ordinal).Select(reference => Locate(proof, reference))];
    }

    // why two folders: a pack is kept with its run, and the pictures are kept with the card: the two under names of their own, a screen's under the same name
    private ProofEvidence Locate(FixProof proof, string reference)
    {
        ProofSide? side = reference switch { "before.png" => ProofSide.Old, "after.png" => ProofSide.New, _ => null };
        if (side is { } picture && proof.Pictures.Contains(picture))
        {
            var folder = FolderOf(proof.Card);
            return Found(reference, folder, Path.GetFileName(PictureOf(folder, picture)));
        }

        if ((proof.VisualBaselines ?? []).Any(v => string.Equals(ProofPng.NameOf(ProofSide.New, v.BaselineKey), reference, StringComparison.Ordinal)))
        {
            return Found(reference, FolderOf(proof.Card), reference);
        }

        var run = proof is { Kind: ProofKind.VerificationPack, Provenance: { } source } && ValidSource(proof.PackDigest, source)
            ? source[ProofSources.Prefix.Length..]
            : null;
        return run is null
            ? new ProofEvidence(reference, FolderOf(proof.Card), Path: null)
            : Found(reference, Path.Combine(FileProofPacks.Root(home), run), reference);
    }

    private static ProofEvidence Found(string reference, string root, string file)
    {
        var path = CanonicalProofPath.Find(root, file);
        return new ProofEvidence(reference, Path.GetFullPath(root), path.IsSuccess ? path.Value : null);
    }
}
