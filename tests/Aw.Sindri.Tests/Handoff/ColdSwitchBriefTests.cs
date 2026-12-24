using Aw.Sindri.Core;
using Aw.Sindri.Core.Handoff;
using Aw.Sindri.Features.CreateHandoffItem;

namespace Aw.Sindri.Tests.Handoff;

/// <summary>Every handoff carries a 5-line cold-switch brief (control-plane hardening PR 2): a missing or malformed one is refused before anything is recorded.</summary>
public sealed class ColdSwitchBriefTests
{
    private static readonly ColdSwitchBrief _good = new("Ship the retry fix", "Repro found, fix not written", "src/Login.cs", "Add the retry test", "none");

    [Fact, Trait("Lane", "unit")]
    public void A_handoff_without_a_brief_is_refused_and_names_the_five_lines()
    {
        var result = new CreateHandoffItemValidator().Validate(new CreateHandoffItemRequest("Title", "ci-bot"));

        Assert.Equal(SindriErrors.InvalidInput.Code, result.Error.Code);
        Assert.Contains("goal, currentState, openFiles, nextAction and blockers", result.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_valid_brief_passes_and_renders_five_lines()
    {
        Assert.True(new CreateHandoffItemValidator().Validate(new CreateHandoffItemRequest("Title", "ci-bot", Brief: _good)).IsSuccess);
        Assert.Equal(
            "goal: Ship the retry fix\ncurrentState: Repro found, fix not written\nopenFiles: src/Login.cs\nnextAction: Add the retry test\nblockers: none",
            _good.Render());
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("goal", "")]
    [InlineData("goal", "   ")]
    [InlineData("currentState", "two\nlines")]
    [InlineData("openFiles", "a\u0007b")]
    [InlineData("nextAction", "x")]
    [InlineData("blockers", "")]
    public void A_line_that_is_empty_or_holds_a_line_break_is_refused_by_name(string line, string text)
    {
        var brief = line switch
        {
            "goal" => _good with { Goal = text },
            "currentState" => _good with { CurrentState = text },
            "openFiles" => _good with { OpenFiles = text },
            "nextAction" => _good with { NextAction = text },
            _ => _good with { Blockers = text },
        };

        var problem = ColdSwitchBrief.Problem(brief);

        if (text == "x")
        {
            Assert.Null(problem);
        }
        else
        {
            Assert.Contains("brief's " + line, problem, StringComparison.Ordinal);
        }
    }

    [Fact, Trait("Lane", "unit")]
    public void A_line_over_300_characters_is_refused()
    {
        Assert.Null(ColdSwitchBrief.Problem(_good with { Goal = new string('g', 300) }));
        Assert.Contains("brief's goal", ColdSwitchBrief.Problem(_good with { Goal = new string('g', 301) }), StringComparison.Ordinal);
    }
}
