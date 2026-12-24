using System.Text.Json.Nodes;
using Aw.Sindri.Core.Boards.Definitions;
using Aw.Sindri.Infrastructure.Profile;

namespace Aw.Sindri.Tests.PublicCheck;

public sealed class BoardDefinitionTests
{
    private const string Yaml = "definition: 1\n" +
        "id: idea-to-shipped\n" +
        "version: 1\n" +
        "columns: [To Do, In Progress]\n" +
        "stages:\n" +
        "  - { id: design, title: Design, column: To Do, workflow: stage-todo-design, then: In Progress, gives: [design] }\n" +
        "events:\n" +
        "  - { id: checks, workflow: event-pr-ci-failed }\n" +
        "settings:\n" +
        "  repo: { type: repo, required: true }\n" +
        "  budget.tokens: { type: number, default: 3000000 }";

    private static string Json(string yaml) => new YamlToJsonConverter().Convert(yaml).Value;

    [Fact, Trait("Lane", "unit")]
    public void Parse_reads_the_stages_events_and_settings()
    {
        var board = BoardDefinition.Parse(Json(Yaml)).Value;

        Assert.Equal(["stage-todo-design", "event-pr-ci-failed"], board.Workflows(), StringComparer.Ordinal);
        Assert.Equal("repo", board.Settings!["repo"].Type);
        Assert.Equal(3000000, board.Settings["budget.tokens"].Default!.GetValue<int>());
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("version: 1", "version: 1\nowner: someone")]
    [InlineData("then: In Progress", "then: Nowhere")]
    [InlineData("type: repo", "type: secret")]
    [InlineData("workflow: stage-todo-design", "workflow: Stage_Todo")]
    [InlineData("definition: 1", "definition: 2")]
    public void Parse_refuses_what_the_format_does_not_have(string from, string to)
    {
        var parsed = BoardDefinition.Parse(Json(Yaml.Replace(from, to, StringComparison.Ordinal)));

        Assert.Equal("SND-BOARD-011", parsed.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public void Parse_refuses_a_null_in_a_list_without_throwing()
    {
        var parsed = BoardDefinition.Parse("""{"definition":1,"id":"b","version":1,"columns":["A"],"stages":[null]}""");

        Assert.Equal("SND-BOARD-011", parsed.Error.Code);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("version: 1", "version: 1\nzz-planted-name: 1")]
    [InlineData("  repo: { type: repo, required: true }", "  zz-planted-name: { type: repo, unknown: 1 }")]
    [InlineData("events:", "bindings:\n  - { column: To Do, on: enter, workflow: w, inputs: { zz-planted-name: 5 } }\nevents:")]
    public void Parse_error_repeats_nothing_of_the_file(string from, string to)
    {
        var parsed = BoardDefinition.Parse(Json(Yaml.Replace(from, to, StringComparison.Ordinal)));

        Assert.Equal("SND-BOARD-011", parsed.Error.Code);
        Assert.DoesNotContain("zz-planted-name", parsed.Error.ToString(), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_schema_names_the_fields_the_reader_reads()
    {
        var path = Path.Combine(RepoRoot(), "schemas", "board-definition.schema.json");
        var schema = JsonNode.Parse(File.ReadAllText(path))!;
        var written = JsonNode.Parse(BoardDefinition.Parse(Json(Yaml)).Value.Write())!.AsObject();

        Assert.All(written, pair => Assert.NotNull(schema["properties"]![pair.Key]));
        Assert.Equal(BoardSettingType.All.Order(StringComparer.Ordinal), schema["$defs"]!["setting"]!["properties"]!["type"]!["enum"]!.AsArray().Select(n => n!.GetValue<string>()).Order(StringComparer.Ordinal));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("@board.repo@", "repo")]
    [InlineData("see @board.repo@", null)]
    [InlineData("@board.@", null)]
    public void Setting_reads_a_place_that_is_exactly_one_setting(string text, string? setting) => Assert.Equal(setting, BoardDefinition.Setting(text));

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
