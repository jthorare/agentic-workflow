using System.Buffers;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Aw.Sindri.Core.Doctor;

namespace Aw.Sindri.Host.CodexHooks;

/// <summary>
/// Doctor's 'codex-hooks-trust' row. Codex skips a hook without a word until its owner trusts it, and it asks again when the command changes. It keeps one
/// hash per position in config.toml; this compares the toolkit's entries with them. No row without an entry of ours.
/// </summary>
/// <param name="codexHome">Codex's folder, with hooks.json and config.toml.</param>
internal sealed partial class CodexTrustDoctorChecks(string codexHome) : IDoctorChecks
{
    private const string Name = "codex-hooks-trust";
    private const string Fix = "open codex, run /hooks and trust the aw:* entries";

    // Codex counts these defaults in the hash.
    private const int DefaultTimeoutSeconds = 600;

    /// <summary>The check over the owner's own Codex folder.</summary>
    internal static CodexTrustDoctorChecks Of(Func<string, string?> environment) => new(
        environment("CODEX_HOME") is { Length: > 0 } set ? set : Path.Combine(environment("HOME") ?? string.Empty, ".codex"));

    public async ValueTask<IReadOnlyList<DoctorCheck>> Run(CancellationToken cancellationToken)
    {
        var file = Path.Combine(codexHome, "hooks.json");
        try
        {
            if (!File.Exists(file))
            {
                return [];
            }

            var ours = Entries(file, await File.ReadAllTextAsync(file, cancellationToken).ConfigureAwait(false));
            if (ours.Count == 0)
            {
                return [];
            }

            var config = Path.Combine(codexHome, "config.toml");
            var trusted = Trusted(File.Exists(config) ? await File.ReadAllTextAsync(config, cancellationToken).ConfigureAwait(false) : string.Empty);
            var skipped = ours.Count(entry => !string.Equals(trusted.GetValueOrDefault(entry.Key), entry.Hash, StringComparison.Ordinal));
            return [skipped == 0
                ? new DoctorCheck(Name, CheckState.Ok, string.Create(CultureInfo.InvariantCulture, $"Codex trusts all {ours.Count} toolkit hooks"), Fix: null)
                : new DoctorCheck(Name, CheckState.Warn,
                    string.Create(CultureInfo.InvariantCulture,
                        $"Codex skips {skipped} of {ours.Count} toolkit hooks: they aren't trusted as they are now"), Fix)];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or RegexMatchTimeoutException)
        {
            return [new DoctorCheck(Name, CheckState.Warn, $"{file} or config.toml beside it can't be read", Fix)];
        }
    }

    private static List<(string Key, string Hash)> Entries(string file, string text)
    {
        using var document = JsonDocument.Parse(text, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var found = new List<(string, string)>();
        foreach (var (name, groups) in Members(document.RootElement, "hooks"))
        {
            var label = Label(name);
            foreach (var (group, g) in Items(groups))
            {
                found.AddRange(Items(group.ValueKind == JsonValueKind.Object && group.TryGetProperty("hooks", out var hooks) ? hooks : default)
                    .Where(static h => Text(h.Item, "command") is { } command && Ours.IsMatch(command))
                    .Select(h => (string.Create(CultureInfo.InvariantCulture, $"{file}:{label}:{g}:{h.Index}"), Hash(label, Text(group, "matcher"), h.Item))));
            }
        }

        return found;
    }

    private static IEnumerable<(string Name, JsonElement Value)> Members(JsonElement root, string name) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Object
            ? value.EnumerateObject().Select(static p => (p.Name, p.Value))
            : [];

    private static IEnumerable<(JsonElement Item, int Index)> Items(JsonElement list) =>
        list.ValueKind == JsonValueKind.Array ? list.EnumerateArray().Select(static (item, i) => (item, i)) : [];

    private static string? Text(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(name, out var value)
            && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    // 'PreToolUse' is 'pre_tool_use' in the key and in the hash.
    private static string Label(string name) => Capital.Replace(name, "_$0").ToLowerInvariant();

    // SHA-256 over the entry as JSON with its keys sorted and its defaults filled in. Codex ignores a matcher on these two events.
    private static string Hash(string label, string? matcher, JsonElement handler)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            writer.WriteStartObject();
            writer.WriteString("event_name", label);
            writer.WriteStartArray("hooks");
            writer.WriteStartObject();
            writer.WriteBoolean("async", value: false);
            writer.WriteString("command", Text(handler, "command"));
            if (Text(handler, "statusMessage") is { } message)
            {
                writer.WriteString("statusMessage", message);
            }

            writer.WriteNumber("timeout", handler.TryGetProperty("timeout", out var set) && set.ValueKind == JsonValueKind.Number
                && set.TryGetInt32(out var seconds) ? seconds : DefaultTimeoutSeconds);
            writer.WriteString("type", "command");
            writer.WriteEndObject();
            writer.WriteEndArray();
            if (matcher is not null && !string.Equals(label, "stop", StringComparison.Ordinal)
                && !string.Equals(label, "user_prompt_submit", StringComparison.Ordinal))
            {
                writer.WriteString("matcher", matcher);
            }

            writer.WriteEndObject();
        }

        return "sha256:" + Convert.ToHexStringLower(SHA256.HashData(buffer.WrittenSpan));
    }

    private static Dictionary<string, string> Trusted(string toml)
    {
        var trusted = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match match in State.Matches(toml))
        {
            trusted[match.Groups["key"].Value] = match.Groups["hash"].Value;
        }

        return trusted;
    }

    [GeneratedRegex("# aw:[a-z0-9-]+$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 500)]
    private static partial Regex Ours { get; }

    [GeneratedRegex("(?<=.)[A-Z]", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 500)]
    private static partial Regex Capital { get; }

    [GeneratedRegex("^\\[hooks\\.state\\.\"(?<key>[^\"\\n]+)\"\\][ \\t\\r]*\\n(?:(?!\\[)[^\\n]*\\n)*?trusted_hash[ \\t]*=[ \\t]*\"(?<hash>[^\"\\n]+)\"",
        RegexOptions.Multiline | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 500)]
    private static partial Regex State { get; }
}
