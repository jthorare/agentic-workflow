using System.Text.Json;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>The part of a page a person marked, cleaned: secrets are out and every text is short. All of it is the page's word.</summary>
/// <param name="Tag">Its tag, such as "button".</param>
/// <param name="Name">What it is called on the page; empty when it has no name.</param>
/// <param name="Path">The page's path, without its query.</param>
/// <param name="Box">Where it stands.</param>
internal sealed record MarkedPart(string Tag, string Name, string Path, PartBox Box)
{
    private const int MaxAnswer = 200_000;
    private const int MaxWord = 40;
    private const int MaxId = 80;
    private const int MaxName = 120;
    private const int MaxPath = 200;
    private const int MaxNumber = 100_000;

    /// <summary>The type of an input, such as "password".</summary>
    public string Type { get; private init; } = string.Empty;

    /// <summary>Its id.</summary>
    public string Id { get; private init; } = string.Empty;

    /// <summary>Its test id.</summary>
    public string TestId { get; private init; } = string.Empty;

    /// <summary>Its role.</summary>
    public string Role { get; private init; } = string.Empty;

    /// <summary>The id or test id of the nearest part around it that has one.</summary>
    public string Within { get; private init; } = string.Empty;

    /// <summary>Whether it is disabled.</summary>
    public bool Disabled { get; private init; }

    /// <summary>Which item of its list it is in, from 1; 0 when it is in none.</summary>
    public int Item { get; private init; }

    /// <summary>How many items that list has.</summary>
    public int Items { get; private init; }

    /// <summary>The window's width in the page's pixels.</summary>
    public int WindowWidth { get; private init; }

    /// <summary>The window's height in the page's pixels.</summary>
    public int WindowHeight { get; private init; }

    /// <summary>A number for the view the page shows, made of its address: another number is another view.</summary>
    public int View { get; private init; }

    /// <summary>Reads the answer of the script. Anything that is not of its shape is no part.</summary>
    /// <param name="answer">The page's answer, or null.</param>
    /// <returns>The part, or null.</returns>
    internal static MarkedPart? Read(string? answer)
    {
        if (answer is null or { Length: 0 or > MaxAnswer })
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(answer);
            // why: some engines give a text back as a JSON string
            return document.RootElement.ValueKind == JsonValueKind.String ? Read(document.RootElement.GetString()) : Of(document.RootElement);
        }
        catch (JsonException)
        {
            // why: the page can answer anything, and what is no JSON names no part
            return null;
        }
        catch (InvalidOperationException)
        {
            // why: a JSON string with half a character in it can't be read as text
            return null;
        }
    }

    private static MarkedPart? Of(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || Word(root, "tag") is not { Length: > 0 } tag || BoxOf(root) is not { } box)
        {
            return null;
        }

        return new MarkedPart(tag, Text(root, "name", MaxName), Text(root, "path", MaxPath), box)
        {
            Type = Word(root, "type"),
            Id = Text(root, "id", MaxId),
            TestId = Text(root, "testId", MaxId),
            Role = Word(root, "role"),
            Within = Text(root, "within", MaxId),
            Disabled = root.TryGetProperty("disabled", out var off) && off.ValueKind == JsonValueKind.True,
            Item = Whole(root, "item"),
            Items = Whole(root, "items"),
            WindowWidth = Whole(root, "windowWidth"),
            WindowHeight = Whole(root, "windowHeight"),
            View = Whole(root, "view"),
        };
    }

    /// <summary>True when another answer is about the same part: it can have moved, and with an id its words can have changed. A test id alone is often on each row of a list.</summary>
    /// <param name="other">The other answer.</param>
    /// <returns>Whether both name one part.</returns>
    internal bool IsSame(MarkedPart other) =>
        (Tag, Type, Role, Id, TestId, Within, Path) == (other.Tag, other.Type, other.Role, other.Id, other.TestId, other.Within, other.Path)
        && (Id.Length > 0 || string.Equals(Name, other.Name, StringComparison.Ordinal));

    // the part of the box that is inside the window
    private static PartBox? BoxOf(JsonElement root)
    {
        if (Number(root, "left") is not { } left || Number(root, "top") is not { } top || Number(root, "width") is not { } width || Number(root, "height") is not { } height)
        {
            return null;
        }

        var (x, y) = (Math.Clamp(left, 0, 1), Math.Clamp(top, 0, 1));
        return new PartBox(x, y, Math.Clamp(left + width, x, 1) - x, Math.Clamp(top + height, y, 1) - y);
    }

    private static string Text(JsonElement root, string name, int most) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? PageText.Clean(value.GetString(), most) : string.Empty;

    // why: a tag, a type and a role are one word, so nothing else of them is kept
    private static string Word(JsonElement root, string name) => string.Concat(Text(root, name, MaxWord).Where(static c => char.IsAsciiLetterOrDigit(c) || c == '-'));

    private static double? Number(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) && double.IsFinite(number) ? number : null;

    private static int Whole(JsonElement root, string name) => Number(root, name) is { } number and >= 0 and <= MaxNumber ? (int)number : 0;
}
