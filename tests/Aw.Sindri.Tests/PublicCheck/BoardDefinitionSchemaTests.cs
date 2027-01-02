using Aw.Sindri.Client.Adapters;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Boards.Definitions;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Infrastructure.Profile;

namespace Aw.Sindri.Tests.PublicCheck;

public sealed class BoardDefinitionSchemaTests
{
    private const string Filter = """{"hasIssue":true,"hasPr":false,"issueKeyPrefix":"BUG-","sourceKind":"pr","titleContains":"t"}""";

    private const string Full = """{"definition":1,"id":"b","version":1,"columns":["A","B"],"""
        + $$""" "stages":[{"id":"s","title":"S","column":"A","workflow":"w","then":"B","needs":["x"],"gives":["y"],"filter":{{Filter}},"inputs":{"k":"v"},"paused":true}],"""
        + $$""" "bindings":[{"column":"A","on":"action","workflow":"w","action":"go","then":"A","inputs":{"k":"v"},"filter":{{Filter}},"paused":true}],"""
        + """ "events":[{"id":"e","workflow":"w","paused":true}],"""
        + """ "settings":{"c":{"type":"choice","required":true,"default":"a","options":["a"]}}}""";

    public static TheoryData<string, Type, string> Levels => new()
    {
        { "", typeof(BoardDefinition), "" },
        { "stages", typeof(BoardStage), "stage" },
        { "stages/filter", typeof(BoardBindingFilter), "filter" },
        { "bindings", typeof(BoardDefinitionBinding), "binding" },
        { "bindings/filter", typeof(BoardBindingFilter), "filter" },
        { "events", typeof(BoardEvent), "event" },
        { "settings/c", typeof(BoardSetting), "setting" },
    };

    private static JsonNode Schema { get; } = JsonNode.Parse(File.ReadAllText(Path.Combine(RepoRoot(), "schemas", "board-definition.schema.json")))!;

    [Theory, Trait("Lane", "unit")]
    [MemberData(nameof(Levels))]
    public void Type_schema_and_reader_have_the_same_fields_at_every_level(string path, Type type, string definition)
    {
        var schema = definition.Length == 0 ? Schema : Schema["$defs"]![definition]!;
        var board = JsonNode.Parse(Full)!;
        var level = At(board, path);
        var fields = type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(Field).Order(StringComparer.Ordinal).ToList();
        var required = type.GetConstructors().SelectMany(static c => c.GetParameters()).Where(static p => !p.HasDefaultValue)
            .Select(p => Field(type.GetProperty(p.Name!)!)).Order(StringComparer.Ordinal);

        Assert.Equal(fields, Sorted(schema["properties"]!.AsObject().Select(static p => p.Key)), StringComparer.Ordinal);
        Assert.Equal(fields, Sorted(level.Select(static p => p.Key)), StringComparer.Ordinal);
        Assert.Equal(required, Sorted((schema["required"]?.AsArray() ?? []).Select(static n => n!.GetValue<string>())), StringComparer.Ordinal);
        Assert.False(schema["additionalProperties"]!.GetValue<bool>());
        Assert.True(BoardDefinition.Parse(board.ToJsonString()).IsSuccess);
        level["zz"] = 1;
        Assert.Equal("SND-BOARD-011", BoardDefinition.Parse(board.ToJsonString()).Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_schema_has_the_enums_and_the_limits_of_the_reader()
    {
        var defs = Schema["$defs"]!;

        Assert.Equal(Sorted(BoardSettingType.All), Sorted(Texts(defs["setting"]!["properties"]!["type"]!["enum"]!)), StringComparer.Ordinal);
        Assert.Equal(
            Sorted([BoardBindingRules.EventEnter, BoardBindingRules.EventExit, BoardBindingRules.EventAction]),
            Sorted(Texts(defs["binding"]!["properties"]!["on"]!["enum"]!)),
            StringComparer.Ordinal);
        Assert.Equal(DefaultBoard.MaxName, defs["name"]!["maxLength"]!.GetValue<int>());
        Assert.Equal(BoardDefinition.MaxText, defs["stage"]!["properties"]!["inputs"]!["additionalProperties"]!["maxLength"]!.GetValue<int>());
        Assert.Equal(BoardDefinition.MaxEntries, Schema["properties"]!["stages"]!["maxItems"]!.GetValue<int>());
        Assert.Equal(int.MaxValue, Schema["properties"]!["version"]!["maximum"]!.GetValue<int>());
        Assert.Equal("^[a-z0-9][a-z0-9-]{0,62}$", defs["workflow"]!["pattern"]!.GetValue<string>());
    }

    [Fact, Trait("Lane", "unit")]
    public void What_is_written_reads_back_the_same()
    {
        var written = BoardDefinition.Parse(Full).Value.Write();

        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(Full), JsonNode.Parse(written)));
    }

    [Fact, Trait("Lane", "unit")]
    public void The_example_of_the_page_parses()
    {
        var page = File.ReadAllText(Path.Combine(RepoRoot(), "docs", "workflows", "shared-boards.md")).ReplaceLineEndings("\n");
        var start = page.IndexOf("```yaml\n", StringComparison.Ordinal) + "```yaml\n".Length;

        var parsed = BoardDefinition.Parse(Json(page[start..page.IndexOf("\n```", start, StringComparison.Ordinal)]));

        Assert.True(parsed.IsSuccess);
        Assert.True(parsed.Value.Events![1].Paused);
    }

    [Fact, Trait("Lane", "unit")]
    public void Every_setting_of_a_board_for_many_repos_can_be_written_without_a_name()
    {
        string[] yaml =
        [
            "definition: 1",
            "id: idea-to-shipped",
            "version: 1",
            "columns: [To Do]",
            "settings:",
            "  repo:             { type: repo,       required: true }",
            "  baseBranch:       { type: branch }",
            "  labels.hold:      { type: label,      default: none }",
            "  reviewers:        { type: logins,     default: [] }",
            "  authors:          { type: logins }",
            "  linear.team:      { type: team,       default: none }",
            "  linear.states:    { type: state,      default: none }",
            "  agents.design:    { type: agent,      default: none }",
            "  agents.build:     { type: agent,      default: none }",
            "  agents.review:    { type: agent,      default: none }",
            "  gate.command:     { type: command,    default: none }",
            "  budget.tokens:    { type: number,     default: 3000000 }",
            "  shipped:          { type: choice,     options: [merged, good-version, check], default: merged }",
            "  events.firstLine: { type: text,       default: none }",
        ];

        var parsed = BoardDefinition.Parse(Json(string.Join('\n', yaml)));

        Assert.Equal(14, parsed.Value.Settings!.Count);
        Assert.Equal("events.firstLine", BoardDefinition.Setting("@board.events.firstLine@"));
    }

    private static string Field(PropertyInfo property) =>
        property.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name ?? JsonNamingPolicy.CamelCase.ConvertName(property.Name);

    // why: a step into a list takes its first entry
    private static JsonObject At(JsonNode root, string path) =>
        path.Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Aggregate(root, static (node, step) => node[step] is JsonArray list ? list[0]! : node[step]!).AsObject();

    private static IEnumerable<string> Sorted(IEnumerable<string> texts) => texts.Order(StringComparer.Ordinal);

    private static IEnumerable<string> Texts(JsonNode list) => list.AsArray().Select(static n => n!.GetValue<string>());

    private static string Json(string yaml) => new YamlToJsonConverter().Convert(yaml).Value;

    private static string RepoRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder!.FullName, "AgenticWorkflow.slnx")))
        {
            folder = folder.Parent;
        }

        return folder.FullName;
    }
}
