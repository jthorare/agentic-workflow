using System.Text;
using Aw.Kernel.Json;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A column rule keeps its skill's fixed arguments, and only safe ones.</summary>
public sealed partial class BoardColumnBindingTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task A_card_that_enters_gets_the_rules_fixed_arguments_also_after_a_restart()
    {
        var rig = await Rig.Start();
        await rig.SaveSkills(new BoardColumnSkill("fix-bug", ColumnSkillInput.Ticket) { Args = "--no-champion" });
        await rig.Restart();
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Fix crash --force", "ENG-12");

        _ = await rig.PersonMoves(card.Id, Doing);

        Assert.Equal("--no-champion", Assert.Single(rig.Columns.Sent).Args);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("")]
    [InlineData(" --a")]
    [InlineData("--a  --b")]
    [InlineData("--")]
    [InlineData("---a")]
    [InlineData("--a\n--b")]
    [InlineData("--a\t--b")]
    [InlineData("--a\n")]
    [InlineData("--a;b")]
    [InlineData("--a|b")]
    [InlineData("--a&b")]
    [InlineData("--a=$HOME")]
    [InlineData("--a=`id`")]
    [InlineData("--a=\"b\"")]
    [InlineData("--a='b'")]
    [InlineData("--a\\b")]
    [InlineData("--a>b")]
    [InlineData("@notes")]
    [InlineData("--a\u200b")]
    public async Task Unsafe_fixed_arguments_are_not_saved(string args)
    {
        var rig = await Rig.Start();

        var saved = await SaveOne(rig, new BoardColumnSkill("review") { Args = args });

        Assert.Equal(SindriErrors.InvalidInput.Code, saved);
        Assert.Equal(0, rig.Harness.Count(EventTypes.BoardColumnRuleSaved));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Fixed_arguments_have_a_longest_length()
    {
        var rig = await Rig.Start();

        Assert.Equal(SindriErrors.InvalidInput.Code, await SaveOne(rig, new BoardColumnSkill("review") { Args = new string('a', 201) }));
        Assert.Null(await SaveOne(rig, new BoardColumnSkill("review") { Args = new string('a', 200) }));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_path_needs_no_output_name()
    {
        var rig = await Rig.Start();

        Assert.Null(await SaveOne(rig, new BoardColumnSkill("specToProvenPR", ColumnSkillInput.Path)));
        Assert.Equal(SindriErrors.InvalidInput.Code, await SaveOne(rig, new BoardColumnSkill("specToProvenPR", ColumnSkillInput.Path) { Output = "two words" }));
        Assert.Equal(SindriErrors.InvalidInput.Code, await SaveOne(rig, new BoardColumnSkill("specToProvenPR", ColumnSkillInput.Ticket) { Output = "spec" }));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_skill_saved_before_the_arguments_reads_and_writes_as_before()
    {
        const string Before = """{"skill":"review","input":"none"}""";

        var read = AwJson.Deserialize<BoardColumnSkill>(Encoding.UTF8.GetBytes(Before), SliceHarness.Json);

        Assert.Null(read.Value.Args);
        Assert.Equal(Before, Encoding.UTF8.GetString(AwJson.Serialize(read.Value, SliceHarness.Json)));
    }

    private static async Task<string?> SaveOne(Rig rig, BoardColumnSkill skill)
    {
        var saved = await rig.Bindings.Save(new SaveBoardBindingRequest(BoardCardsHarness.Bugs.Value, Doing, BoardBindingRules.EventEnter, Workflow: null, Skills: [skill]), Token);
        return saved.IsError ? saved.Error.Code : null;
    }
}
