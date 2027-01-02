using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.FixProofs;

/// <summary>Reads and writes the 'evidence-pack/v1' file of a proof: which card and commit it is about, and its outcomes.</summary>
public static class PackOutcomeExtractor
{
    /// <summary>The largest pack.</summary>
    public const int MaxBytes = 512 * 1024;

    private const string Schema = "evidence-pack/v1";

    /// <summary>Reads a pack that must be about this card at this commit.</summary>
    /// <param name="pack">The file's bytes.</param>
    /// <param name="card">The card.</param>
    /// <param name="head">The commit, as 40 hex characters.</param>
    /// <returns>The outcomes, SND-PROOF-007 when the pack is about something else, SND-PROOF-009 when it says that the change failed, or SND-PROOF-008 when it proves nothing.</returns>
    public static Result<ProofPackContent> Extract(ReadOnlyMemory<byte> pack, BoardCardId card, string head)
    {
        if (pack.Length is 0 or > MaxBytes)
        {
            return Mismatch("the pack is empty or larger than 512 KiB");
        }

        try
        {
            using var document = JsonDocument.Parse(pack, new JsonDocumentOptions { MaxDepth = ProofOutcomeJson.Depth });
            return Read(document.RootElement, card, head);
        }
        catch (JsonException)
        {
            return Mismatch("the pack is no JSON, or is nested too deep");
        }
    }

    /// <summary>The pack of outcomes that were printed and not written to a file.</summary>
    /// <param name="card">The card.</param>
    /// <param name="head">The commit.</param>
    /// <param name="content">The outcomes.</param>
    /// <returns>The file's bytes.</returns>
    public static byte[] Write(BoardCardId card, string head, ProofPackContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var pack = new JsonObject
        {
            ["schema"] = Schema,
            ["card_id"] = card.Value,
            ["head"] = head,
            ["verdict"] = "PASS",
            ["needs_subjective"] = content.NeedsSubjective,
            ["outcomes"] = new JsonArray([.. content.Outcomes.Select(static o => (JsonNode?)ProofOutcomeJson.Write(o))]),
        };
        return Encoding.UTF8.GetBytes(pack.ToJsonString());
    }

    private static Result<ProofPackContent> Read(JsonElement root, BoardCardId card, string head)
    {
        if (Other(root, card, head) is { } why)
        {
            return Mismatch(why);
        }

        if (Is(root, "verdict", "FAIL"))
        {
            return SindriErrors.ProofCommandFailed.With("The pack's verdict is FAIL");
        }

        if (!Is(root, "verdict", "PASS"))
        {
            return SindriErrors.ProofOutcomeMissing.With("The pack's verdict is not PASS");
        }

        var needs = root.TryGetProperty("needs_subjective", out var flag) ? flag.ValueKind : JsonValueKind.False;
        if (needs is not (JsonValueKind.True or JsonValueKind.False))
        {
            return SindriErrors.ProofOutcomeMissing.With("'needs_subjective' is true or false");
        }

        return Content(root, needs == JsonValueKind.True);
    }

    private static Result<ProofPackContent> Content(JsonElement root, bool needsSubjective)
    {
        var outcomes = Outcomes(root);
        var visuals = ProofVisualRules.Read(root);
        return outcomes.IsError ? outcomes.Error
            : visuals.IsError ? visuals.Error
            : ProofVisualRules.Problem(visuals.Value) is { } problem ? problem
            : new ProofPackContent(
                outcomes.Value,
                // why the screens: the pull request's own code may have written the pack, so a program's 'looks right' is not enough
                needsSubjective || outcomes.Value.Any(static o => o.Kind == ProofOutcomeKind.Subjective)
                    || visuals.Value.Any(ProofVisualRules.NeedsEyes))
            {
                Visuals = visuals.Value,
            };
    }

    // Why the pack is about something else, or null.
    private static string? Other(JsonElement root, BoardCardId card, string head) =>
        root.ValueKind != JsonValueKind.Object || !Is(root, "schema", Schema) ? "the file is no " + Schema
        : !Is(root, "card_id", card.Value) ? $"the pack is not about the card {card.Value}"
        : !FixProof.IsCommit(head) || !Is(root, "head", head) ? $"the pack is not about the commit {head}"
        : null;

    private static Result<IReadOnlyList<ProofOutcome>> Outcomes(JsonElement root)
    {
        var outcomes = new List<ProofOutcome>();
        if (root.TryGetProperty("outcomes", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var element in list.EnumerateArray())
            {
                var read = ProofOutcomeJson.Read(element);
                if (read.IsError)
                {
                    return read.Error;
                }

                outcomes.Add(read.Value);
            }
        }

        return ProofOutcomeJson.Checked(outcomes);
    }

    private static bool Is(JsonElement root, string name, string expected) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.ValueEquals(expected);

    private static Error Mismatch(string why) =>
        SindriErrors.ProofHeadMismatch.With($"The proof can't be used: {why} (fix: run the proof again on the pull request's live head)");
}
