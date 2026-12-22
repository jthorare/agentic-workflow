using System.Text.Json;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>Reads what `rex new` and `rex block ls` answer.</summary>
internal sealed partial class RexCliSessions
{
    private static (string Session, string Block, string? Window)? ParseCreated(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (ValidId(Str(root, "session_id")) is not { } sid || !TryArray(root, "initial_windows", out var windows) || windows.GetArrayLength() == 0)
            {
                return null;
            }

            var firstWindow = windows[0];
            var wid = ValidId(Str(firstWindow, "window_id"));
            if (!TryArray(firstWindow, "block_ids", out var blocks) || blocks.GetArrayLength() == 0)
            {
                return null;
            }

            var bid = blocks[0].ValueKind == JsonValueKind.String ? ValidId(blocks[0].GetString()) : null;
            return bid is not null ? (sid, bid, wid) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static (string Session, string Block, string? Window)? ParsePlacedBlock(string sessionId, string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!TryArray(doc.RootElement, "blocks", out var blocks))
            {
                return null;
            }

            foreach (var item in blocks.EnumerateArray())
            {
                if (string.Equals(Str(item, "placement"), "placed", StringComparison.Ordinal) && ValidId(Str(item, "block_id")) is { } bid)
                {
                    return (sessionId, bid, ValidId(Str(item, "window_id")));
                }
            }
        }
        catch (JsonException)
        {
            // ignore malformed rex block ls output
        }

        return null;
    }

    private static bool TryArray(JsonElement obj, string name, out JsonElement array) =>
        obj.TryGetProperty(name, out array) && array.ValueKind == JsonValueKind.Array;

    private static string? Str(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var val) && val.ValueKind == JsonValueKind.String ? val.GetString() : null;

    private static string? ValidId(string? value) =>
        value is { Length: > 0 } && RexBlockId.IsValid(value) ? value : null;
}
