using System.Text.Json;
using Aw.Kernel;

namespace Aw.Evidence.Core.Ios;

/// <summary>
/// Reads what 'aw-ui-driver tree' prints. By hand, because a tree of 64 levels (the driver's limit) is over 128 levels of JSON and the package's options stop at 64.
/// </summary>
public static class PhoneTreeReader
{
    private const int DriverLevels = 64;
    private static readonly JsonDocumentOptions _deep = new() { MaxDepth = (DriverLevels * 2) + 8 };

    /// <summary>Reads a tree.</summary>
    /// <param name="utf8Json">The file's bytes.</param>
    /// <returns>The app's outermost element, or AW-EVIDENCE-001 when it isn't a tree or the driver cut it: a part nobody looked at must not pass.</returns>
    public static Result<PhoneNode> Read(ReadOnlyMemory<byte> utf8Json)
    {
        try
        {
            using var document = JsonDocument.Parse(utf8Json, _deep);
            var root = Node(document.RootElement.GetProperty("root"));
            return Levels(root) > DriverLevels
                ? EvidenceErrors.Invalid.With($"the app's elements nest deeper than the {DriverLevels} levels the driver reports")
                : root;
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return EvidenceErrors.Invalid.With($"not an element tree: {e.Message}");
        }
    }

    private static PhoneNode Node(JsonElement e) => new(
        e.GetProperty("type").GetString() ?? string.Empty,
        e.GetProperty("name").GetString(),
        e.GetProperty("text").GetString(),
        e.GetProperty("visible").GetBoolean(),
        e.GetProperty("enabled").GetBoolean(),
        e.GetProperty("x").GetDouble(),
        e.GetProperty("y").GetDouble(),
        e.GetProperty("width").GetDouble(),
        e.GetProperty("height").GetDouble(),
        [.. e.GetProperty("children").EnumerateArray().Select(Node)]);

    private static int Levels(PhoneNode node) => 1 + node.Children.Select(Levels).DefaultIfEmpty().Max();
}
