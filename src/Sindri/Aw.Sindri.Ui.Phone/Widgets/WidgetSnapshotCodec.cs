using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Redaction;
using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.Widgets;

/// <summary>
/// Source-generated UTF-8 JSON serializer and deserializer for <see cref="WidgetSnapshot"/> enforcing <see cref="IRedactor"/> scrubbing and the 64 KB
/// payload cap on both read and write.
/// </summary>
internal static class WidgetSnapshotCodec
{
    private static readonly JsonSerializerOptions _json = AwJson.CreateOptions(WidgetSnapshotJsonContext.Default);

    private static readonly (int MaxItems, int MaxTitleChars, bool DropSubtitles)[] _trimSteps =
    [
        (WidgetSnapshot.MaxItemsPerSection, 160, true),
        (3, 120, true),
        (1, 80, true),
        (0, 64, true),
    ];

    /// <summary>Sanitizes <paramref name="snapshot"/> through <paramref name="redactor"/> and encodes it within the 64 KB cap.</summary>
    /// <param name="snapshot">The snapshot to encode.</param>
    /// <param name="redactor">Optional redactor; defaults to <see cref="Redactor.Default"/>.</param>
    /// <returns>UTF-8 JSON bytes guaranteed to be &lt;= 64 KB, or an error when it still cannot fit.</returns>
    internal static Result<byte[]> Serialize(WidgetSnapshot snapshot, IRedactor? redactor = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var clean = WidgetSnapshot.Sanitize(snapshot, redactor);
        var bytes = AwJson.Serialize(clean, _json);
        if (bytes.Length <= WidgetSnapshot.MaxSnapshotBytes)
        {
            return bytes;
        }

        foreach (var (maxItems, maxTitleChars, dropSubtitles) in _trimSteps)
        {
            var trimmed = WidgetSnapshot.Trim(clean, maxItems, maxTitleChars, dropSubtitles);
            bytes = AwJson.Serialize(trimmed, _json);
            if (bytes.Length <= WidgetSnapshot.MaxSnapshotBytes)
            {
                return bytes;
            }
        }

        return WidgetSnapshotErrors.TooLarge.With(WidgetSnapshotErrors.TooLarge.Title);
    }

    /// <summary>Validates the 64 KB read-side size limit and decodes a UTF-8 JSON <see cref="WidgetSnapshot"/>.</summary>
    /// <param name="utf8Json">The raw UTF-8 JSON bytes.</param>
    /// <returns>The decoded snapshot, or an error.</returns>
    internal static Result<WidgetSnapshot> Deserialize(ReadOnlySpan<byte> utf8Json) =>
        BoundedJsonCodec.Deserialize<WidgetSnapshot>(utf8Json, WidgetSnapshot.MaxSnapshotBytes, _json, WidgetSnapshotErrors.Bounded);
}
