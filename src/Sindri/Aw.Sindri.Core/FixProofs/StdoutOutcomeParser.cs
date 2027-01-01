using System.Text.Json;
using Aw.Kernel;

namespace Aw.Sindri.Core.FixProofs;

/// <summary>Reads the outcomes a proof command printed. Nothing is read before the command ended with 0.</summary>
public static class StdoutOutcomeParser
{
    /// <summary>What an outcome line starts with.</summary>
    public const string Marker = "SINDRI_PROOF_OUTCOME_JSON:";

    /// <summary>The most outcome lines that are read.</summary>
    public const int MaxLines = 64;

    /// <summary>The most characters that are read, from the end of the output.</summary>
    public const int MaxCharacters = 64 * 1024;

    /// <summary>Reads the outcome lines.</summary>
    /// <param name="exitCode">How the command ended.</param>
    /// <param name="stdout">What it printed.</param>
    /// <returns>The outcomes, SND-PROOF-009 when the command failed, or SND-PROOF-008 when it proved nothing.</returns>
    public static Result<ProofPackContent> Parse(int exitCode, string stdout)
    {
        ArgumentNullException.ThrowIfNull(stdout);
        if (exitCode != 0)
        {
            return SindriErrors.ProofCommandFailed.With(
                string.Create(System.Globalization.CultureInfo.InvariantCulture, $"The proof command ended with {exitCode}, so nothing it printed counts"));
        }

        var outcomes = new List<ProofOutcome>();
        foreach (var line in Tail(stdout).EnumerateLines())
        {
            var text = line.Trim();
            if (!text.StartsWith(Marker, StringComparison.Ordinal))
            {
                continue;
            }

            if (outcomes.Count == MaxLines)
            {
                return SindriErrors.ProofOutcomeMissing.With(
                    string.Create(System.Globalization.CultureInfo.InvariantCulture, $"The proof command printed more than {MaxLines} outcome lines"));
            }

            var read = One(text[Marker.Length..].ToString());
            if (read.IsError)
            {
                return read.Error;
            }

            outcomes.Add(read.Value);
        }

        var found = ProofOutcomeJson.Checked(outcomes);
        return found.IsError
            ? found.Error
            : new ProofPackContent(found.Value, NeedsSubjective: outcomes.Exists(static o => o.Kind == ProofOutcomeKind.Subjective));
    }

    private static ReadOnlySpan<char> Tail(string stdout) => stdout.Length <= MaxCharacters ? stdout : stdout.AsSpan(stdout.Length - MaxCharacters);

    private static Result<ProofOutcome> One(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = ProofOutcomeJson.Depth });
            return ProofOutcomeJson.Read(document.RootElement);
        }
        catch (JsonException)
        {
            return SindriErrors.ProofOutcomeMissing.With("The proof command printed an outcome line that is no JSON");
        }
    }
}
