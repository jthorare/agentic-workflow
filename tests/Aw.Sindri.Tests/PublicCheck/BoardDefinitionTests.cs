using Aw.Sindri.Client.Adapters;
using System.Globalization;
using Aw.Sindri.Core.Boards.Definitions;
using Aw.Sindri.Infrastructure.Profile;

namespace Aw.Sindri.Tests.PublicCheck;

public sealed class BoardDefinitionTests
{
    private const string Head = """{"definition":1,"id":"b","version":1,""";

    private const string Planted = "zz-planted-name";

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
    [InlineData("""
        "stages":[null]
        """, "stage 1")]
    [InlineData("""
        "bindings":[null]
        """, "binding 1")]
    [InlineData("""
        "events":[null]
        """, "event 1")]
    [InlineData("""
        "settings":{"repo":null}
        """, "setting 1")]
    [InlineData("""
        "stages":[{"id":"s","title":"S","column":"A","workflow":"w","needs":[null]}]
        """, "stage 1, need 1")]
    [InlineData("""
        "stages":[{"id":"s","title":"S","column":"A","workflow":"w","gives":[null]}]
        """, "stage 1, give 1")]
    [InlineData("""
        "stages":[{"id":"s","title":"S","column":"A","workflow":"w","inputs":{"k":null}}]
        """, "stage 1, input 1")]
    [InlineData("""
        "bindings":[{"column":"A","on":"enter","workflow":"w","inputs":{"k":null}}]
        """, "binding 1, input 1")]
    [InlineData("""
        "bindings":[{"column":"A","on":"enter","workflow":"w","then":null}]
        """, "binding 1, 'then'")]
    [InlineData("""
        "bindings":[{"column":"A","on":"enter","workflow":"w","filter":{"hasPr":null}}]
        """, "binding 1, 'filter', 'hasPr'")]
    [InlineData("""
        "settings":{"a":{"type":"repo","default":null}}
        """, "setting 1, 'default'")]
    [InlineData("""
        "settings":{"a":{"type":"choice","options":[null]}}
        """, "setting 1, option 1")]
    [InlineData("""
        "stages":[{},{"extra":[null]}]
        """, "stage 2")]
    [InlineData("""
        "stages":null
        """, "'stages'")]
    public void Parse_refuses_every_null_and_names_its_entry(string member, string place)
    {
        var parsed = BoardDefinition.Parse(Head + "\"columns\":[\"A\"]," + member + "}");

        Assert.Equal("SND-BOARD-011", parsed.Error.Code);
        Assert.Contains(place + ": no value may be null", parsed.Error.ToString(), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Parse_refuses_a_null_column() =>
        Assert.Equal("SND-BOARD-011", BoardDefinition.Parse(Head + """ "columns":["A",null]}""").Error.Code);

    [Theory, Trait("Lane", "unit")]
    [InlineData("version: 1", "version: 1\nzz-planted-name: 1")]
    [InlineData("  repo: { type: repo, required: true }", "  zz-planted-name: { type: repo, unknown: 1 }")]
    [InlineData("events:", "bindings:\n  - { column: To Do, on: enter, workflow: w, inputs: { zz-planted-name: 5 } }\nevents:")]
    [InlineData("then: In Progress", "then: zz-planted-name")]
    [InlineData("id: design", "id: zz-planted-name_")]
    [InlineData("type: repo", "type: zz-planted-name")]
    [InlineData("type: repo, required: true", "type: repo, default: zz-planted-name")]
    public void Parse_error_repeats_nothing_of_the_file(string from, string to)
    {
        var parsed = BoardDefinition.Parse(Json(Yaml.Replace(from, to, StringComparison.Ordinal)));

        Assert.Equal("SND-BOARD-011", parsed.Error.Code);
        Assert.DoesNotContain(Planted, parsed.Error.ToString(), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Parse_refuses_a_field_written_twice_without_naming_it()
    {
        var parsed = BoardDefinition.Parse(Head + """ "columns":["A"],"settings":{"zz-planted-name":{"type":"repo"},"zz-planted-name":{"type":"repo"}}}""");

        Assert.Equal("SND-BOARD-011", parsed.Error.Code);
        Assert.DoesNotContain(Planted, parsed.Error.ToString(), StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("""{"\uD800":null}""")]
    [InlineData("{}")]
    [InlineData("""{"definition":1,"id":"b","version":1,"columns":["\uD800"]}""")]
    [InlineData("""{"definition":1,"id":"b","version":1,"columns":["A"],"settings":{"a":{"type":"agent","default":"\uD800"}}}""")]
    public void Parse_never_throws(string json) => Assert.Equal("SND-BOARD-011", BoardDefinition.Parse(json).Error.Code);

    [Fact, Trait("Lane", "unit")]
    public void Parse_never_throws_on_half_a_surrogate_pair_in_the_text() =>
        Assert.Equal("SND-BOARD-011", BoardDefinition.Parse("{\"id\":\"" + '\uD800' + "\"}").Error.Code);

    [Theory, Trait("Lane", "unit")]
    [InlineData("columns: [To Do, In Progress]", "columns: []")]
    [InlineData("columns: [To Do, In Progress]", "columns: [To Do, In Progress, '']")]
    [InlineData("columns: [To Do, In Progress]", "columns: [To Do, In Progress, to do]")]
    [InlineData("definition: 1", "definition: 2")]
    [InlineData("version: 1", "version: 0")]
    [InlineData("version: 1", "version: 1\nowner: someone")]
    [InlineData("then: In Progress", "then: Nowhere")]
    [InlineData("workflow: stage-todo-design", "workflow: Stage_Todo")]
    [InlineData("workflow: stage-todo-design", "workflow: w234567890123456789012345678901234567890123456789012345678901234")]
    [InlineData("workflow: event-pr-ci-failed", "workflow: Event_Checks")]
    [InlineData("id: idea-to-shipped", "id: Idea")]
    [InlineData("id: design", "id: Design")]
    [InlineData("id: checks", "id: the checks")]
    [InlineData("events:", "events:\n  - { id: checks, workflow: w }")]
    [InlineData("stages:", "stages:\n  - { id: design, title: D, column: To Do, workflow: w }")]
    [InlineData("events:", "bindings:\n  - { column: To Do, on: leave, workflow: w }\nevents:")]
    [InlineData("events:", "bindings:\n  - { column: To Do, on: action, workflow: w }\nevents:")]
    [InlineData("events:", "bindings:\n  - { column: To Do, on: enter, action: go, workflow: w }\nevents:")]
    [InlineData("events:", "bindings:\n  - { column: To Do, on: enter, workflow: w, filter: { owner: sam } }\nevents:")]
    [InlineData("budget.tokens:", "Budget:")]
    [InlineData("type: repo", "type: secret")]
    [InlineData("default: 3000000", "default: many")]
    [InlineData("type: repo, required: true", "type: repo, default: acme/app")]
    [InlineData("type: repo, required: true", "type: repo, options: [a]")]
    [InlineData("type: repo, required: true", "type: logins, default: [sam]")]
    [InlineData("type: repo, required: true", "type: choice")]
    [InlineData("type: repo, required: true", "type: choice, options: [a, b], default: c")]
    public void Parse_refuses_what_breaks_a_rule(string from, string to)
    {
        var parsed = BoardDefinition.Parse(Json(Yaml.Replace(from, to, StringComparison.Ordinal)));

        Assert.Equal("SND-BOARD-011", parsed.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_list_takes_200_entries_and_no_more()
    {
        static string Events(int count) => Head + "\"columns\":[\"A\"],\"events\":["
            + string.Join(',', Enumerable.Range(0, count).Select(static i => string.Create(CultureInfo.InvariantCulture, $$"""{"id":"e{{i}}","workflow":"w"}""")))
            + "]}";

        Assert.True(BoardDefinition.Parse(Events(BoardDefinition.MaxEntries)).IsSuccess);
        Assert.Equal("SND-BOARD-011", BoardDefinition.Parse(Events(BoardDefinition.MaxEntries + 1)).Error.Code);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("@board.repo@", "repo")]
    [InlineData("see @board.repo@", null)]
    [InlineData("@board.@", null)]
    public void Setting_reads_a_place_that_is_exactly_one_setting(string text, string? setting) => Assert.Equal(setting, BoardDefinition.Setting(text));
}
