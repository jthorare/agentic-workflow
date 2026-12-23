using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launch.Argv;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Infrastructure.Mate;

/// <summary>
/// The Mate's record in one owner-only JSON file, <c lang="text">&lt;home&gt;/mate/state.json</c> (issue 5966).
/// A home whose Mate was started by a build older than this file has the Mate's <c lang="text">mcp.json</c> and no record:
/// that reads as a wanted Mate with no agent, so a Mate that still runs is brought back once and nothing else is started.
/// </summary>
/// <param name="folder">The Mate's folder.</param>
internal sealed class FileMateRecordStore(string folder) : IMateRecordStore
{
    private const string Wanted = "wanted";
    private const string Agent = "agent";
    private const string Conversation = "conversation";
    private const string Note = "note";
    private readonly string _path = Path.Combine(folder, "state.json");

    public Result<MateRecord?> Load()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return Results.Success<MateRecord?>(File.Exists(Path.Combine(folder, "mcp.json")) ? new MateRecord(Wanted: true) : null);
            }

            using var document = JsonDocument.Parse(File.ReadAllBytes(_path));
            var root = document.RootElement;
            var agent = AgentId.TryFrom(Text(root, Agent), out var id) ? id : (AgentId?)null;
            return Results.Success<MateRecord?>(new MateRecord(root.GetProperty(Wanted).GetBoolean(), agent, SessionIdRules.Parse(Text(root, Conversation)), Text(root, Note)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or KeyNotFoundException)
        {
            return SindriErrors.MateStartFailed.With("the Mate's record can't be read: " + e.Message);
        }
    }

    public Result<Unit> Save(MateRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        try
        {
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream))
            {
                writer.WriteStartObject();
                writer.WriteBoolean(Wanted, record.Wanted);
                writer.WriteString(Agent, record.Agent?.Value);
                writer.WriteString(Conversation, record.Conversation?.Value);
                writer.WriteString(Note, record.Note);
                writer.WriteEndObject();
            }

            OwnerOnly.EnsureDirectory(folder);
            OwnerOnly.WriteAtomically(_path, stream.ToArray());
            return Unit.Value;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.MateStartFailed.With("the Mate's record can't be saved: " + e.Message);
        }
    }

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
