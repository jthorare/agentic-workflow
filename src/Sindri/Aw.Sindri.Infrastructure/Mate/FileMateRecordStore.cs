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
    private const string ForwarderPort = "forwarderPort";
    private const string Launch = "launch";
    private const string RexBlock = "rexBlock";
    private const string Model = "model";
    private const string Effort = "effort";
    private const string Picked = "picked";
    private const string Resent = "resent";
    private const string Others = "others";
    private const string Out = "out";
    private const string Next = "next";
    private readonly string _path = Path.Combine(folder, "state.json");

    public Result<MateRecord?> Load()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return Results.Success(File.Exists(Path.Combine(folder, "mcp.json")) ? new MateRecord(Wanted: true) : null);
            }

            using var document = JsonDocument.Parse(File.ReadAllBytes(_path));
            var root = document.RootElement;
            return Results.Success<MateRecord?>(new MateRecord(root.GetProperty(Wanted).GetBoolean(), Id(root), SessionIdRules.Parse(Text(root, Conversation)), Text(root, Note))
            {
                ForwarderPort = Port(root),
                RexBlock = Text(root, RexBlock),
                Launch = LaunchId.TryFrom(Text(root, Launch), out var launch) ? launch : null,
                Model = Text(root, Model),
                Effort = Text(root, Effort),
                Picked = Flag(root, Picked),
                Resent = Text(root, Resent),
                Others = Map(root, Others, static v => v.GetString() is { } text ? SessionIdRules.Parse(text) : null),
                Out = Map<DateTimeOffset>(root, Out, static v => v.TryGetDateTimeOffset(out var until) ? until : null),
                Next = root.TryGetProperty(Next, out var next) && next.ValueKind == JsonValueKind.Object && Id(next) is { } then ? new MateChoice(then, Text(next, Model), Text(next, Effort), Flag(next, Picked)) : null,
            });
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
                if (record.ForwarderPort is { } port)
                {
                    writer.WriteNumber(ForwarderPort, port);
                }

                writer.WriteString(Launch, record.Launch?.Value);
                writer.WriteString(RexBlock, record.RexBlock);
                WriteSwitches(writer, record);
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

    // What issue 5696 added. A record without it, from an older build, reads as a Mate that never changed its agent.
    private static void WriteSwitches(Utf8JsonWriter writer, MateRecord record)
    {
        writer.WriteString(Model, record.Model);
        writer.WriteString(Effort, record.Effort);
        writer.WriteBoolean(Picked, record.Picked);
        writer.WriteString(Resent, record.Resent);
        if (record.Others is { } others)
        {
            writer.WriteStartObject(Others);
            foreach (var (agent, conversation) in others)
            {
                writer.WriteString(agent, conversation.Value);
            }

            writer.WriteEndObject();
        }

        if (record.Out is { } gone)
        {
            writer.WriteStartObject(Out);
            foreach (var (agent, until) in gone)
            {
                writer.WriteString(agent, until);
            }

            writer.WriteEndObject();
        }

        if (record.Next is { } next)
        {
            writer.WriteStartObject(Next);
            writer.WriteString(Agent, next.Agent.Value);
            writer.WriteString(Model, next.Model);
            writer.WriteString(Effort, next.Effort);
            writer.WriteBoolean(Picked, next.Picked);
            writer.WriteEndObject();
        }
    }

    private static Dictionary<string, T>? Map<T>(JsonElement root, string name, Func<JsonElement, T?> read)
        where T : struct
    {
        if (!root.TryGetProperty(name, out var map) || map.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var found = new Dictionary<string, T>(StringComparer.Ordinal);
        foreach (var entry in map.EnumerateObject().Where(static e => e.Value.ValueKind == JsonValueKind.String))
        {
            if (read(entry.Value) is { } value)
            {
                found[entry.Name] = value;
            }
        }

        return found.Count > 0 ? found : null;
    }

    private static int? Port(JsonElement root) =>
        root.TryGetProperty(ForwarderPort, out var port) && port.TryGetInt32(out var number) ? number : null;

    private static AgentId? Id(JsonElement of) => AgentId.TryFrom(Text(of, Agent), out var id) ? id : null;

    private static bool Flag(JsonElement of, string name) => of.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
