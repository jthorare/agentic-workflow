using System.Security.Cryptography;
using System.Text;
using Aw.CodeIndex.Core.Model;

namespace Aw.CodeIndex.Core.Planning;

/// <summary>The structure layer's stamp: what changes the rows a parse stores (spec §5.2).</summary>
public static class StructureStamp
{
    private const string ModelMark = "+model=";

    // The first model a release shipped adds nothing to the stamp, so the indexes made with it stay as they are.
    private const string FirstModel = "nomic-embed-text:latest@sha256:0a109f422b47e3a30ba2b10eca18548e944e8a23073ee3f3e947efcf3c45e59f";

    /// <summary>The one parser label of a set of parsers: their versions, ordered and joined with '+'.</summary>
    /// <param name="versions">The registered parsers' version words.</param>
    /// <returns>The label, as the first part of the stamp.</returns>
    public static string ParserVersions(IEnumerable<string> versions)
    {
        ArgumentNullException.ThrowIfNull(versions);
        return string.Join('+', versions.Order(StringComparer.Ordinal));
    }

    /// <summary>Builds the stamp from the parser's id and the settings that shape stored rows.</summary>
    /// <param name="parserVersion">The parser's version label.</param>
    /// <param name="utilityGlobs">The profile's utility globs.</param>
    /// <param name="scrubPatterns">The profile's extra scrub patterns.</param>
    /// <returns>The parser id and the first 8 hex digits of a hash of the two lists; order and repeats don't matter.</returns>
    public static string Compute(string parserVersion, IReadOnlyList<string> utilityGlobs, IReadOnlyList<string> scrubPatterns)
    {
        ArgumentException.ThrowIfNullOrEmpty(parserVersion);
        ArgumentNullException.ThrowIfNull(utilityGlobs);
        ArgumentNullException.ThrowIfNull(scrubPatterns);
        var text = new StringBuilder("utility\n");
        AppendSorted(text, utilityGlobs);
        _ = text.Append("scrub\n");
        AppendSorted(text, scrubPatterns);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString()));
        return $"{parserVersion}:{Convert.ToHexStringLower(hash.AsSpan(0, 4))}";
    }

    /// <summary>The stamp with the embedding model on it: under another model every file is read again, which drops the old model's vectors and brings back the texts.</summary>
    /// <param name="stamp">What <see cref="Compute"/> gave.</param>
    /// <param name="model">The model's identity (<see cref="Ports.IEmbedder.IdentityFor"/>).</param>
    /// <returns>The stamp; unchanged for the first model.</returns>
    public static string WithModel(string stamp, string model)
    {
        ArgumentNullException.ThrowIfNull(stamp);
        ArgumentNullException.ThrowIfNull(model);
        return IsFirst(model) ? stamp : stamp + ModelMark + model;
    }

    /// <summary>Whether an index's files were read for another embedding model, so that its vectors are not this model's.</summary>
    /// <param name="layers">The index's layer rows; with no structure row the answer is false.</param>
    /// <param name="model">The model's identity now.</param>
    /// <returns>True when only a build can bring the vectors up to date.</returns>
    public static bool ReadForAnotherModel(IReadOnlyList<LayerRecord> layers, string model)
    {
        ArgumentNullException.ThrowIfNull(layers);
        ArgumentNullException.ThrowIfNull(model);
        if (layers.FirstOrDefault(static l => l.Layer == LayerName.Structure) is not { } structure)
        {
            return false;
        }

        return IsFirst(model)
            ? structure.Stamp.Contains(ModelMark, StringComparison.Ordinal)
            : !structure.Stamp.EndsWith(ModelMark + model, StringComparison.Ordinal);
    }

    private static bool IsFirst(string model) => string.Equals(model, FirstModel, StringComparison.Ordinal);

    private static void AppendSorted(StringBuilder text, IReadOnlyList<string> values)
    {
        foreach (var value in values.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            _ = text.Append(value.Length).Append(':').Append(value).Append('\n');
        }
    }
}
