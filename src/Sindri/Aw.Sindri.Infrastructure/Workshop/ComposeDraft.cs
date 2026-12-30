using System.Text.Json;
using Aw.Sindri.Core.Workshop;
using Aw.Sindri.Infrastructure.Profile;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>Drafts one command that starts the services of the compose file that the repo doesn't build. Only the names of the services are read.</summary>
internal static class ComposeDraft
{
    private static readonly string[] _files = ["compose.yaml", "compose.yml", "docker-compose.yaml", "docker-compose.yml"];

    internal static void Add(RepoFolder repo, DraftParts parts)
    {
        if (_files.FirstOrDefault(repo.Has) is not { } file)
        {
            return;
        }

        if (repo.Read(file) is not { } yaml || YamlToJson.TryConvert(System.Text.Encoding.UTF8.GetString(yaml), out var converted) is not null)
        {
            parts.Note($"Sindri couldn't read {file}. Add the command that starts its services.");
            return;
        }

        using var json = NodeDraft.Json(converted);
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
