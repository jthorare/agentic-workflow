using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Redaction;

namespace Aw.Sindri.Ui.Phone.Widgets;

/// <summary>
/// Source-generated UTF-8 JSON serializer and deserializer for <see cref="WidgetSnapshot"/> enforcing <see cref="IRedactor"/> scrubbing and the 64 KB
/// payload cap on both read and write.
/// </summary>
public static class WidgetSnapshotCodec
{
    private static readonly (int MaxItems, int MaxTitleChars, bool DropSubtitles)[] _trimSteps =
    [
        (WidgetSnapshot.MaxItemsPerSection, 160, true),
        (3, 120, true),
        (1, 80, true),
        (0, 64, true),
    ];

    /// <summary>Gets the shared <see cref="AwJson"/> options backed by <see cref="WidgetSnapshotJsonContext"/>.</summary>
    public static JsonSerializerOptions JsonOptions { get; } = AwJson.CreateOptions(WidgetSnapshotJsonContext.Default);

    /// <summary>Sanitizes <paramref name="snapshot"/> through <paramref name="redactor"/> and encodes it within the 64 KB cap.</summary>
    /// <param name="snapshot">The snapshot to encode.</param>
    /// <param name="redactor">Optional redactor; defaults to <see cref="Redactor.Default"/>.</param>
    /// <returns>UTF-8 JSON bytes guaranteed to be &lt;= 64 KB, or an error when it still cannot fit.</returns>
    public static Result<byte[]> Serialize(WidgetSnapshot snapshot, IRedactor? redactor = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var clean = WidgetSnapshot.Sanitize(snapshot, redactor);
        var bytes = AwJson.Serialize(clean, JsonOptions);
        if (bytes.Length <= WidgetSnapshot.MaxSnapshotBytes)
        {
            return bytes;
        }

        foreach (var (maxItems, maxTitleChars, dropSubtitles) in _trimSteps)
        {
            var trimmed = WidgetSnapshot.Trim(clean, maxItems, maxTitleChars, dropSubtitles);
            bytes = AwJson.Serialize(trimmed, JsonOptions);
            if (bytes.Length <= WidgetSnapshot.MaxSnapshotBytes)
            {
                return bytes;
            }
        }

        return new Error("WIDGET-SNAPSHOT-TOO-LARGE", ErrorKind.Invalid, $"Widget snapshot exceeds the {WidgetSnapshot.MaxSnapshotBytes} byte limit.");
    }

    /// <summary>Validates the 64 KB read-side size limit and decodes a UTF-8 JSON <see cref="WidgetSnapshot"/>.</summary>
    /// <param name="utf8Json">The raw UTF-8 JSON bytes.</param>
    /// <returns>The decoded snapshot, or an error.</returns>
    public static Result<WidgetSnapshot> Deserialize(ReadOnlySpan<byte> utf8Json)
    {
        if (utf8Json.IsEmpty)
        {
            return new Error("WIDGET-SNAPSHOT-EMPTY", ErrorKind.Invalid, "Widget snapshot payload is empty.");
        }

        if (utf8Json.Length > WidgetSnapshot.MaxSnapshotBytes)
        {
            return new Error("WIDGET-SNAPSHOT-TOO-LARGE", ErrorKind.Invalid, $"Widget snapshot exceeds the {WidgetSnapshot.MaxSnapshotBytes} byte limit.");
        }

        var parsed = AwJson.Deserialize<WidgetSnapshot>(utf8Json, JsonOptions);
        return parsed.IsError
            ? new Error("WIDGET-SNAPSHOT-INVALID", ErrorKind.Invalid, parsed.Error.Message)
            : parsed.Value;
    }
}
