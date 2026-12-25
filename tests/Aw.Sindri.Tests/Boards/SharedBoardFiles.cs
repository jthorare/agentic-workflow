using System.Text;
using System.Text.Json.Nodes;
using Aw.Sindri.Core.Boards.Definitions;
using Aw.Sindri.Infrastructure.Profile;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The shared board folder `templates/boards/idea-to-shipped/`, its settings filled for `acme/app` as docs/workflows/shared-boards.md says.</summary>
internal static class SharedBoardFiles
{
    public static string Root { get; } = FindRepoRoot();

    public static string Folder { get; } = Path.Combine(Root, "templates", "boards", "idea-to-shipped");

    public static IEnumerable<string> Slugs => Directory.EnumerateFiles(Path.Combine(Folder, "workflows"), "*.yaml")
        .Select(Path.GetFileNameWithoutExtension).OfType<string>().Order(StringComparer.Ordinal);

    public static string FileOf(string slug) => Path.Combine(Folder, "workflows", slug + ".yaml");

    public static Dictionary<string, string> Settings(string firstLine = "Team: work") => new(StringComparer.Ordinal)
    {
        ["repo"] = "app",
        ["repo.slug"] = "acme/app",
        ["github"] = "github:work",
        ["linear"] = "linear:work",
        ["linear.states.done"] = "Done",
        ["author"] = "octocat",
        ["events.firstLine"] = firstLine,
        ["baseBranch"] = "main",
        ["gate.command"] = "make check",
        ["gate.where"] = "team",
        ["gate.team"] = "acme",
        ["agents.design"] = "none",
        ["agents.build"] = "none",
        ["agents.review"] = "none",
    };

    public static JsonObject Read(string path)
    {
        var problem = YamlToJson.TryConvert(File.ReadAllText(path), out var bytes);
        Assert.Null(problem);
        return JsonNode.Parse(Encoding.UTF8.GetString(bytes))!.AsObject();
    }

    public static JsonObject Render(string slug, Dictionary<string, string>? settings = null) =>
        Fill(Read(FileOf(slug)), settings ?? Settings())!.AsObject();

    // why: a place that is exactly one setting with the value `none` leaves its line or list item out
    private static JsonNode? Fill(JsonNode? node, Dictionary<string, string> settings) => node switch
    {
        JsonObject map => new JsonObject(map.Where(p => !Dropped(p.Value, settings))
            .Select(p => KeyValuePair.Create(p.Key, Fill(p.Value, settings)))),
        JsonArray list => new JsonArray([.. list.Where(i => !Dropped(i, settings)).Select(i => Fill(i, settings))]),
        JsonValue value when value.TryGetValue<string>(out var text) => JsonValue.Create(Filled(text, settings)),
        _ => node?.DeepClone(),
    };

    private static bool Dropped(JsonNode? node, Dictionary<string, string> settings) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) && BoardDefinition.Setting(text) is { } name
        && string.Equals(settings[name], "none", StringComparison.Ordinal);

    private static string Filled(string text, Dictionary<string, string> settings) =>
        settings.Aggregate(text, static (done, s) => done.Replace(BoardDefinition.PlaceOf(s.Key), s.Value, StringComparison.Ordinal));

    private static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "templates", "boards")) && Directory.Exists(Path.Combine(dir.FullName, "skills")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Could not locate the repository root holding templates/boards and skills");
    }
}
