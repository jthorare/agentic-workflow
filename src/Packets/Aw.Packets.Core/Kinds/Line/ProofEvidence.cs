using System.Globalization;
using System.Security.Cryptography;

namespace Aw.Packets.Core.Kinds.Line;

/// <summary>
/// PKT-PRF-009: an evidence ref whose path starts 'app-run/' or 'evidence/' points into the proof pack, so the pack must
/// hold that exact file and its bytes must hash to the recorded sha256. A path outside the pack (a run area, a viewer URL)
/// is the project proof reader's to resolve: this check never reads the network, a database or another directory.
/// </summary>
internal static class ProofEvidence
{
    private static readonly string[] _inPack = ["app-run/", "evidence/"];

    /// <summary>The failures, and how many refs point outside the pack.</summary>
    /// <param name="file">acceptance.json, already matching its schema.</param>
    /// <param name="present">The pack's files by path.</param>
    /// <returns>The failures and the outside count.</returns>
    public static (List<(string Where, string Message, string Fix)> Failures, int Outside) Check(AcceptanceFile file, IReadOnlyDictionary<string, ReadOnlyMemory<byte>> present)
    {
        var failures = new List<(string Where, string Message, string Fix)>();
        var outside = 0;
        for (var i = 0; i < file.Items.Count; i++)
        {
            for (var j = 0; j < file.Items[i].Evidence.Count; j++)
            {
                var evidence = file.Items[i].Evidence[j];
                if (!_inPack.Any(p => evidence.Path.StartsWith(p, StringComparison.Ordinal)))
                {
                    outside++;
                    continue;
                }

                var where = $"items[{i.ToString(CultureInfo.InvariantCulture)}].evidence[{j.ToString(CultureInfo.InvariantCulture)}]";
                if (Problem(evidence, present) is { } problem)
                {
                    failures.Add((where, problem.Message, problem.Fix));
                }
            }
        }

        return (failures, outside);
    }

    private static (string Message, string Fix)? Problem(EvidenceRef evidence, IReadOnlyDictionary<string, ReadOnlyMemory<byte>> present)
    {
        if (evidence.Path.Split('/').Any(static segment => segment.Length == 0 || string.Equals(segment, ".", StringComparison.Ordinal) || string.Equals(segment, "..", StringComparison.Ordinal)))
        {
            return ($"evidence path {evidence.Path} is not a plain path to a file in the pack.", "Point the evidence at the artifact's own path under app-run/ or evidence/.");
        }

        if (!present.TryGetValue(evidence.Path, out var bytes))
        {
            return ($"evidence path {evidence.Path} is not a file of the pack.", "Add the artifact to the pack (and to packet.json's links), or point the evidence at the file that is there.");
        }

        var actual = "sha256:" + Convert.ToHexStringLower(SHA256.HashData(bytes.Span));
        return string.Equals(actual, evidence.Sha256.Value, StringComparison.Ordinal)
            ? null
            : ($"{evidence.Path} hashes to {actual}, not the recorded {evidence.Sha256.Value}: the artifact changed after the run recorded it.", "Re-run the check that produced the artifact and record its new hash; never edit an artifact by hand.");
    }
}
