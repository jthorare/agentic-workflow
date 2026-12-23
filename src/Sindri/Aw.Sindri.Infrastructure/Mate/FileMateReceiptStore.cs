using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Infrastructure.Mate;

/// <summary>The receipts of the messages to the Mate in one owner-only JSON file: ids, fingerprints and outcomes, never a text.</summary>
/// <param name="path">The file.</param>
internal sealed class FileMateReceiptStore(string path) : IMateReceiptStore
{
    private const string Floor = "floor";
    private const string Receipts = "receipts";
    private const string Id = "id";
    private const string Fingerprint = "fingerprint";
    private const string Outcome = "outcome";

    private static readonly Dictionary<string, MateSend> _outcomes = Enum.GetValues<MateSend>().ToDictionary(static s => s.ToString(), StringComparer.Ordinal);

    public Result<MateReceipts> Load()
    {
        try
        {
            if (!File.Exists(path))
            {
                return MateReceipts.None;
            }

            using var document = JsonDocument.Parse(File.ReadAllBytes(path));
            var root = document.RootElement;
            var floor = root.GetProperty(Floor) is { ValueKind: not JsonValueKind.Null } youngest ? IdOf(youngest) : (MateMessageId?)null;
            return new MateReceipts([.. root.GetProperty(Receipts).EnumerateArray().Select(Read)], floor);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return SindriErrors.MateReceiptsInvalid.With(e.Message);
        }
    }

    public Result<Unit> Save(MateReceipts receipts)
    {
        ArgumentNullException.ThrowIfNull(receipts);
        try
        {
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream))
            {
                Write(writer, receipts);
            }

            OwnerOnly.EnsureDirectory(Path.GetDirectoryName(path) ?? ".");
            OwnerOnly.WriteAtomically(path, stream.ToArray());
            return Unit.Value;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.MateReceiptsInvalid.With(e.Message);
        }
    }

    private static MateReceipt Read(JsonElement row) => new(
        IdOf(row.GetProperty(Id)),
        row.GetProperty(Fingerprint).GetString() ?? throw new FormatException("a receipt has no fingerprint"),
        row.GetProperty(Outcome).GetString() is not { } word ? null
            : _outcomes.TryGetValue(word, out var outcome) ? outcome : throw new FormatException("a receipt has an outcome Sindri doesn't know"));

    private static MateMessageId IdOf(JsonElement value) => MateMessageId.TryFrom(value.GetString(), out var id) ? id : throw new FormatException("a receipt has no message id");

    private static void Write(Utf8JsonWriter writer, MateReceipts receipts)
    {
        writer.WriteStartObject();
        writer.WriteString(Floor, receipts.Floor?.Value);
        writer.WriteStartArray(Receipts);
        foreach (var receipt in receipts.Kept)
        {
            writer.WriteStartObject();
            writer.WriteString(Id, receipt.Message.Value);
            writer.WriteString(Fingerprint, receipt.Fingerprint);
            writer.WriteString(Outcome, receipt.Outcome?.ToString());
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }
}
