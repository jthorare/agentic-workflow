using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Infrastructure.Mate;

/// <summary>The watch's progress in one owner-only JSON file.</summary>
/// <param name="path">The file.</param>
internal sealed class FileMateCursorStore(string path) : IMateCursorStore
{
    private const string Ack = "ack";
    private const string Offered = "offered";
    private const string Cutoff = "cutoff";

    public Result<MateProgress?> Load()
    {
        try
        {
            if (!File.Exists(path))
            {
                return Results.Success<MateProgress?>(value: null);
            }

            using var document = JsonDocument.Parse(File.ReadAllBytes(path));
            var root = document.RootElement;
            return Results.Success<MateProgress?>(new MateProgress(root.GetProperty(Ack).GetInt64(), Optional(root, Offered), Optional(root, Cutoff)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return SindriErrors.MateProgressInvalid.With(e.Message);
        }
    }

    public Result<Unit> Save(MateProgress progress)
    {
        ArgumentNullException.ThrowIfNull(progress);
        try
        {
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream))
            {
                writer.WriteStartObject();
                writer.WriteNumber(Ack, progress.Ack);
                Write(writer, Offered, progress.Offered);
                Write(writer, Cutoff, progress.Cutoff);
                writer.WriteEndObject();
            }

            OwnerOnly.EnsureDirectory(Path.GetDirectoryName(path) ?? ".");
            OwnerOnly.WriteAtomically(path, stream.ToArray());
            return Unit.Value;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.MateProgressInvalid.With(e.Message);
        }
    }

    private static long? Optional(JsonElement root, string name) => root.GetProperty(name) is { ValueKind: not JsonValueKind.Null } value ? value.GetInt64() : null;

    private static void Write(Utf8JsonWriter writer, string name, long? value)
    {
        if (value is { } number)
        {
            writer.WriteNumber(name, number);
        }
        else
        {
            writer.WriteNull(name);
        }
    }
}
