using System.Text.Json;
using Aw.Sindri.Core.Workshop;
using Aw.Sindri.Infrastructure.Profile;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>Drafts one command that starts the services of the compose file that the repo doesn't build. Only the names of the services are read.</summary>
internal static class ComposeDraft
{
    private static readonly string[] _files = ["compose.yaml", "compose.yml", "docker-compose.yaml", "docker-compose.yml"];

    private static readonly string[] _processFiles = ["process-compose.yaml", "process-compose.yml"];

    internal static void Processes(RepoFolder repo, DraftParts parts)
    {
        if (_processFiles.FirstOrDefault(repo.Has) is not { } file)
        {
            return;
        }

        using var json = Read(repo, file);
        if (NodeDraft.Property(json?.RootElement, "processes") is not { ValueKind: JsonValueKind.Object } processes)
        {
            parts.Note($"Sindri couldn't read the processes in {file}.");
            return;
        }

        var names = processes.EnumerateObject().Where(static p => IsName(p.Name) && p.Value.ValueKind == JsonValueKind.Object)
            .Select(static p => p.Name).Order(StringComparer.Ordinal).Take(21).ToList();
        if (names.Count == 0)
        {
            return;
        }

        _ = parts.From.Add(file);
        parts.Note($"{file} declares these processes: {string.Join(", ", names.Take(20))}{(names.Count > 20 ? ", …" : string.Empty)}.");
        if (parts.Servers.Count == 0)
        {
            _ = parts.Server("process-compose", ["process-compose", "up", "-f", file, "--tui=false", "--no-server", "--disable-dotenv"], dir: null, settings: null);
            parts.Note("Review all processes before approval. Check that the web process reads PORT.");
        }
        else
        {
            parts.Note("Check whether these processes replace the drafted servers. Sindri left process-compose out to avoid starting them twice.");
        }
    }

    private static JsonDocument? Read(RepoFolder repo, string file) =>
        repo.Read(file) is { } yaml && YamlToJson.TryConvert(System.Text.Encoding.UTF8.GetString(yaml), out var converted) is null ? NodeDraft.Json(converted) : null;

    internal static void Add(RepoFolder repo, DraftParts parts)
    {
        if (_files.FirstOrDefault(repo.Has) is not { } file)
        {
            return;
        }

        using var json = Read(repo, file);
        if (json is null)
        {
            parts.Note($"Sindri couldn't read {file}. Add the command that starts its services.");
            return;
        }

        if (NodeDraft.Property(json?.RootElement, "services") is not { ValueKind: JsonValueKind.Object } services)
        {
            return;
        }

        var all = services.EnumerateObject().Where(static s => IsName(s.Name)).ToList();
        var built = all.Where(static s => NodeDraft.Property(s.Value, "build") is not null).Select(static s => s.Name).ToList();
        var started = all.Select(static s => s.Name).Except(built, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        if (built.Count > 0)
        {
            parts.Note($"Left out, because the repo builds them: {string.Join(", ", built)}.");
        }

        if (started.Count == 0)
        {
            return;
        }

        _ = parts.From.Add(file);
        parts.Commands.Insert(0, new WorkshopStep("services", WorkshopStepKind.Command, ["docker", "compose", "-f", file, "up", "-d", "--wait", .. started]));
        parts.Note("Stopping the app does not stop the services that 'services' started.");
    }

    private static bool IsName(string name) => name.Length is > 0 and <= 60 && char.IsAsciiLetterOrDigit(name[0]) && name.All(static c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-');
}
