using Aw.Sindri.Client.Adapters;
using Aw.Kernel;
using Aw.Sindri.Core.Boards.Definitions;
using Aw.Sindri.Infrastructure.Profile;

namespace Aw.Sindri.Tests.PublicCheck;

public sealed class BoardDefinitionEntryTests
{
    private const string Board = "definition: 1\n" +
        "id: idea-to-shipped\n" +
        "version: 1\n" +
        "columns: [To Do, In Progress, Done]\n" +
        "stages:\n" +
        "  - { id: design, title: Design, column: To Do, workflow: design, then: In Progress }\n" +
        "  - { id: build, title: Build, column: In Progress, workflow: build, then: Done }\n" +
        "bindings:\n" +
        "  - { column: Done, on: exit, workflow: leave }\n" +
        "settings:\n" +
        "  repo: { type: repo, required: true }\n" +
        "  budget: { type: number, default: 5 }";

    private static Result<BoardDefinition> Parsed(string from, string to)
    {
        Assert.Contains(from, Board, StringComparison.Ordinal);
        return BoardDefinition.Parse(new YamlToJsonConverter().Convert(Board.Replace(from, to, StringComparison.Ordinal)).Value);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("then: Done", "then:", "stage 2, 'then'")]
    [InlineData("id: build,", "id: build, zz-planted-name: x,", "stage 2:")]
    [InlineData("id: build, title: Build,", "id: build,", "stage 2:")]
    [InlineData("on: exit", "on: [x]", "binding 1, 'on'")]
    [InlineData("type: number, default: 5", "type: number, required: maybe", "setting 2, 'required'")]
    [InlineData("budget: { type: number, default: 5 }", "zz-planted-name: { type: number, zz-planted-name: 5 }", "setting 2:")]
    [InlineData("version: 1", "version: one", "'version'")]
    [InlineData("version: 1", "version: 1\nzz-planted-name: 1", "the file:")]
    public void A_refusal_of_a_board_file_names_the_entry_and_no_line(string from, string to, string place)
    {
        var message = Parsed(from, to).Error.ToString();

        Assert.Contains(place, message, StringComparison.Ordinal);
        Assert.DoesNotContain("line ", message, StringComparison.Ordinal);
        Assert.DoesNotContain("zz-planted-name", message, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("workflow: build, then: Done", "workflow: build, then: To Do", "stage 1 and stage 2")]
    [InlineData("column: Done, on: exit, workflow: leave", "column: In Progress, on: exit, workflow: leave, then: To Do", "send a card round")]
    [InlineData("on: exit, workflow: leave", "on: enter, workflow: leave, then: To Do, filter: { hasPr: true }", "send a card round")]
    [InlineData("workflow: build, then: Done", "workflow: build, then: In Progress", "stage 2: 'then' is its own 'column'")]
    [InlineData("workflow: build, then: Done", "workflow: build, then: In Progress, paused: true", "stage 2: 'then' is its own 'column'")]
    [InlineData("column: Done, on: exit, workflow: leave", "column: To Do, on: enter, workflow: design", "stage 1 and binding 1")]
    [InlineData("  - { column: Done, on: exit, workflow: leave }", "  - { column: Done, on: enter, workflow: w, filter: { issueKeyPrefix: A- } }\n  - { column: Done, on: enter, workflow: w, filter: { issueKeyPrefix: B- } }", "binding 1 and binding 2")]
    public void Parse_refuses_what_a_live_board_would_refuse(string from, string to, string names)
    {
        var parsed = Parsed(from, to);

        Assert.Equal("SND-BOARD-011", parsed.Error.Code);
        Assert.Contains(names, parsed.Error.ToString(), StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("workflow: build, then: Done }", "workflow: build, then: Done }\n  - { id: design, title: D, column: Done, workflow: d }", "stage 1 and stage 3 have the same 'id'")]
    [InlineData("settings:", "events:\n  - { id: zz-planted-name, workflow: a }\n  - { id: other, workflow: b }\n  - { id: zz-planted-name, workflow: c }\nsettings:", "event 1 and event 3 have the same 'id'")]
    public void A_doubled_id_names_both_entries_and_not_the_id(string from, string to, string names)
    {
        var message = Parsed(from, to).Error.ToString();

        Assert.Contains(names, message, StringComparison.Ordinal);
        Assert.DoesNotContain("zz-planted-name", message, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("workflow: build, then: Done", "workflow: build, then: To Do, paused: true")]
    [InlineData("on: exit, workflow: leave", "on: action, action: again, workflow: leave, then: Done")]
    [InlineData("column: Done, on: exit, workflow: leave", "column: To Do, on: enter, workflow: other")]
    [InlineData("workflow: leave", "workflow: triage-")]
    [InlineData("workflow: design", "workflow: pr--checks")]
    public void Parse_takes_what_a_live_board_takes(string from, string to) => Assert.True(Parsed(from, to).IsSuccess);

    [Fact, Trait("Lane", "unit")]
    public void Parse_refuses_an_invisible_mark_in_a_name() => Assert.True(Parsed("title: Build", "title: \"Bu\\uFEFFild\"").IsError);
}
