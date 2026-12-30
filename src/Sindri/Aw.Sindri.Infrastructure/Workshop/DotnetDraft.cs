using System.Text.Json;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>Drafts one server for each .NET project whose launch profile serves a web address. Only the profile's name goes into the draft: no address and no variable of it.</summary>
internal static class DotnetDraft
{
    private const int MaxDepth = 4;
    private const int MaxFolders = 2000;

    private static readonly HashSet<string> _skipped = new(StringComparer.Ordinal) { "node_modules", "bin", "obj", "artifacts", "dist", "build" };

    internal static void Add(RepoFolder repo, DraftParts parts)
    {
        var seen = 0;
        var next = new Queue<(string Folder, int Depth)>([(string.Empty, 0)]);
        while (next.TryDequeue(out var at) && seen++ < MaxFolders)
        {
            Project(repo, parts, at.Folder);
            if (at.Depth == MaxDepth)
            {
                continue;
            }

            foreach (var child in repo.Folders(at.Folder).Where(static f => !f.StartsWith('.') && !_skipped.Contains(f)))
            {
                next.Enqueue((RepoFolder.Under(at.Folder, child), at.Depth + 1));
            }
        }
    }

    private static void Project(RepoFolder repo, DraftParts parts, string folder)
    {
        var settings = RepoFolder.Under(folder, "Properties/launchSettings.json");
        if (!repo.Has(settings) || repo.Files(folder).Where(static f => f.EndsWith(".csproj", StringComparison.Ordinal)).ToList() is not [var project] || WebProfile(repo.Read(settings)) is not { } profile)
        {
            return;
        }

        var path = RepoFolder.Under(folder, project);
        var env = repo.Has(RepoFolder.Under(folder, ".env")) ? RepoFolder.Under(folder, ".env") : null;
        string[] run = ["dotnet", "run", "--project", path, "--launch-profile", profile, "--", "--urls", "http://127.0.0.1:{port}"];
        if (parts.Server(Path.GetFileNameWithoutExtension(project), run, dir: null, env) is null)
        {
            return;
        }

        _ = parts.From.Add(path);
        _ = parts.From.Add(settings);
    }

    // the first profile that runs the project itself and names an address
    private static string? WebProfile(byte[]? bytes)
    {
        using var json = NodeDraft.Json(bytes);
        if (NodeDraft.Property(json?.RootElement, "profiles") is not { ValueKind: JsonValueKind.Object } profiles)
        {
            return null;
        }

        foreach (var profile in profiles.EnumerateObject())
        {
            if (NodeDraft.Property(profile.Value, "commandName") is { ValueKind: JsonValueKind.String } name && name.ValueEquals("Project") && NodeDraft.Property(profile.Value, "applicationUrl") is not null)
            {
                return profile.Name;
            }
        }

        return null;
    }
}
