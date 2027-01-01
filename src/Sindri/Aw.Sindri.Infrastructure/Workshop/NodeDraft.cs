using System.Text.Json;
using Aw.Sindri.Core.Workshop;
using Aw.Sindri.Infrastructure.Profile;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>Drafts one server for each package with a 'dev' or 'start' script. A script's text is looked at and never copied: the draft runs the script by its name.</summary>
internal static class NodeDraft
{
    private const int MaxPackages = 64;

    private static readonly (string File, string Tool)[] _locks =
        [("bun.lock", "bun"), ("bun.lockb", "bun"), ("pnpm-lock.yaml", "pnpm"), ("pnpm-workspace.yaml", "pnpm"), ("yarn.lock", "yarn"), ("package-lock.json", "npm")];

    internal static void Add(RepoFolder repo, DraftParts parts)
    {
        var apps = Packages(repo).Select(folder => (folder, Script: Serve(repo, folder))).Where(static p => p.Script is not null).ToList();

        // why: in a monorepo the script at the top starts all of its apps at once, on ports of their own choice
        if (apps.Exists(static p => p.folder.Length > 0))
        {
            if (apps.RemoveAll(static p => p.folder.Length == 0) > 0)
            {
                parts.Note("The top package's script is left out, because workspaces have scripts of their own.");
            }
        }

        if (apps.Count == 0)
        {
            return;
        }

        var (lockFile, tool) = _locks.FirstOrDefault(l => repo.Has(l.File)) is { File: { } file } found ? (file, found.Tool) : (null, "npm");
        if (lockFile is not null)
        {
            _ = parts.From.Add(lockFile);
        }

        var install = string.Equals(lockFile, "package-lock.json", StringComparison.Ordinal) ? "ci" : "install";
        parts.Commands.Add(new WorkshopStep("install", WorkshopStepKind.Command, [tool, install]));
        foreach (var (folder, script) in apps)
        {
            if (script is { } serve)
            {
                Server(repo, parts, tool, folder, serve);
            }
        }
    }

    private static void Server(RepoFolder repo, DraftParts parts, string tool, string folder, (string Name, string Text) script)
    {
        var words = script.Text.Split([' ', '\t', '&', ';', '|'], StringSplitOptions.RemoveEmptyEntries);
        var page = words.Contains("vite", StringComparer.Ordinal) || words.Contains("next", StringComparer.Ordinal);
        var own = words.Any(static w => string.Equals(w, "-p", StringComparison.Ordinal) || w.StartsWith("--port", StringComparison.Ordinal));
        var wanted = Path.GetFileName(folder.Length == 0 ? repo.Root : folder);
        if (parts.Server(wanted, Words(tool, script.Name, page && !own), folder.Length == 0 ? null : folder, repo.Settings(RepoFolder.Under(folder, ".env"))) is not { } name)
        {
            return;
        }

        _ = parts.From.Add(RepoFolder.Under(folder, "package.json"));
        if (page)
        {
            _ = parts.Pages.Add(name);
        }

        Check(parts, name, script.Name, page, own);
    }

    // npm passes on only what comes after '--'
    private static List<string> Words(string tool, string script, bool port)
    {
        List<string> run = [tool, "run", script];
        if (port)
        {
            run.AddRange(string.Equals(tool, "npm", StringComparison.Ordinal) ? ["--", "--port", "{port}"] : ["--port", "{port}"]);
        }

        return run;
    }

    private static void Check(DraftParts parts, string name, string script, bool page, bool own)
    {
        if (own)
        {
            parts.Note($"The script '{script}' of '{name}' names a port of its own. Write {{port}} in its place.");
        }
        else if (!page)
        {
            parts.Note($"Sindri sets PORT for '{name}'. Check that its program reads it.");
        }
    }

    // 'dev', else 'start', with its text
    private static (string Name, string Text)? Serve(RepoFolder repo, string folder)
    {
        using var json = Json(repo.Read(RepoFolder.Under(folder, "package.json")));
        if (Property(json?.RootElement, "scripts") is not { } scripts)
        {
            return null;
        }

        foreach (var name in (string[])["dev", "start"])
        {
            if (Property(scripts, name) is { ValueKind: JsonValueKind.String } text && text.GetString() is { Length: > 0 } script)
            {
                return (name, script);
            }
        }

        return null;
    }

    // the top package and each workspace; 'apps/*' and 'apps/**' are the folders right below 'apps'
    private static IEnumerable<string> Packages(RepoFolder repo)
    {
        var folders = new SortedSet<string>(StringComparer.Ordinal);
        var left = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pattern in Patterns(repo).Distinct(StringComparer.Ordinal).Take(MaxPackages))
        {
            var out_ = pattern.StartsWith('!');
            var clean = pattern.TrimStart('!');
            clean = clean.StartsWith("./", StringComparison.Ordinal) ? clean[2..] : clean;
            var deep = clean.EndsWith("/*", StringComparison.Ordinal) || clean.EndsWith("/**", StringComparison.Ordinal);
            var at = clean.TrimEnd('*').TrimEnd('/');
            if (at.Length == 0 || string.Equals(at, ".", StringComparison.Ordinal) || at.Contains('*', StringComparison.Ordinal) || at.Split('/').Contains("..", StringComparer.Ordinal))
            {
                continue;
            }

            (out_ ? (ICollection<string>)left : folders).AddEach(deep ? repo.Folders(at).Select(f => at + "/" + f) : [at]);
        }

        return ((IEnumerable<string>)[string.Empty]).Concat(folders.Where(f => !left.Contains(f)).Take(MaxPackages));
    }

    private static void AddEach(this ICollection<string> to, IEnumerable<string> folders)
    {
        foreach (var folder in folders)
        {
            to.Add(folder);
        }
    }

    // the root package.json has a list, or an object with the list 'packages'; pnpm has a file of its own
    private static IEnumerable<string> Patterns(RepoFolder repo)
    {
        using var root = Json(repo.Read("package.json"));
        var declared = Property(root?.RootElement, "workspaces");
        var pnpm = repo.Read("pnpm-workspace.yaml") is { } yaml && YamlToJson.TryConvert(System.Text.Encoding.UTF8.GetString(yaml), out var converted) is null ? converted : null;
        using var other = Json(pnpm);
        return [.. Strings(declared is { ValueKind: JsonValueKind.Object } ? Property(declared, "packages") : declared), .. Strings(Property(other?.RootElement, "packages"))];
    }

    private static List<string> Strings(JsonElement? list) =>
        list is { ValueKind: JsonValueKind.Array } items ? [.. items.EnumerateArray().Where(static i => i.ValueKind == JsonValueKind.String).Select(static i => i.GetString() ?? string.Empty)] : [];

    internal static JsonElement? Property(JsonElement? of, string name) => of is { ValueKind: JsonValueKind.Object } map && map.TryGetProperty(name, out var value) ? value : null;

    // why: half a surrogate pair parses, and throws only when the string is asked for; the file counts as not there
    private static void Decode(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                _ = property.Name;
                Decode(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                Decode(item);
            }
        }
        else if (element.ValueKind == JsonValueKind.String)
        {
            _ = element.GetString();
        }
    }

    internal static JsonDocument? Json(byte[]? bytes)
    {
        if (bytes is null)
        {
            return null;
        }

        try
        {
            var text = bytes.AsMemory(bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]) ? 3 : 0);
            var json = JsonDocument.Parse(text, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            Decode(json.RootElement);
            return json;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            return null;
        }
    }
}
