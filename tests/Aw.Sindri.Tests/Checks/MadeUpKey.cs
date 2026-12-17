using Aw.Sindri.Core.Checks;

namespace Aw.Sindri.Tests.Checks;

/// <summary>A made-up PEM key for the staged scan's tests (#5283), built from parts so no source line holds a key header.</summary>
internal static class MadeUpKey
{
    /// <summary>One 64-column base64 body line. It differs per <paramref name="index"/> and matches no rule by itself.</summary>
    internal static string BodyLine(int index) =>
        string.Concat(Enumerable.Repeat(string.Concat("Ab3dE6gH9jK2mN5p", (char)('A' + (index % 26)), "+/"), 4))[..64];

    /// <summary>The BEGIN line for a label ('RSA', 'EC', 'OPENSSH', 'ENCRYPTED', or empty for PKCS#8).</summary>
    internal static string Begin(string label) => Header("BEGIN", label);

    /// <summary>The END line for a label.</summary>
    internal static string End(string label) => Header("END", label);

    /// <summary>The lines of a key file: BEGIN, <paramref name="bodyLines"/> body lines and, when <paramref name="terminated"/>, END.</summary>
    internal static IReadOnlyList<string> FileLines(string label, int bodyLines = 3, bool terminated = true) =>
        [Begin(label), .. Enumerable.Range(0, bodyLines).Select(BodyLine), .. Enumerable.Repeat(End(label), terminated ? 1 : 0)];

    /// <summary>The texts as added lines of <paramref name="path"/>, numbered from <paramref name="firstLine"/> without a gap.</summary>
    internal static IReadOnlyList<AddedLine> Added(string path, int firstLine, IEnumerable<string> texts) =>
        [.. texts.Select((text, i) => new AddedLine(path, firstLine + i, text))];

    private static string Header(string edge, string label) =>
        string.Concat("-----", edge, " ", label.Length == 0 ? string.Empty : label + " ", "PRIV", "ATE ", "KEY", "-----");
}
