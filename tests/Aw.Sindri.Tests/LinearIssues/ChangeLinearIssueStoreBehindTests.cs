using System.Text.Json;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Context.Testing.Linear;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Linear;
using Aw.Sindri.Features.LinearIssues;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.LinearReads;
using static Aw.Sindri.Tests.LinearIssues.LinearIssueRows;

namespace Aw.Sindri.Tests.LinearIssues;

/// <summary>
/// An edit whose answer is read from a store that is behind Linear (#5603): the store missed the write (SND-LINEAR-013), or Linear already held the change.
/// The answer is what the sheet draws, so its edited fields are Linear's, not the store's.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class ChangeLinearIssueStoreBehindTests
{
    private const string NewTitle = "Document the retry budget";

    private readonly FakeContextLinearWrites _writes = new();
    private readonly FakeLinearWriteGate _gate = new();
    private readonly FakeLinearSideFacts _side = new FakeLinearSideFacts()
        .WithTeam(new LinearLookupsResponse(new LinearTeamRef(EngId, "ENG", "Engineering"), KnownInstants.Epoch, [], [], [], []))
        .WithTeamsPicked(picked: true);

    private readonly FakeLinearIssueFacts _facts = new FakeLinearIssueFacts().WithSource(Connected(Viewer)).WithDetails(new LinearIssueDetailFacts(Row("ENG-12", Viewer), "The description", Removed: false, []));

    [Fact]
    public async Task A_title_linear_took_and_the_store_missed_is_the_title_the_answer_carries()
    {
        _writes.SetLive(Live("Title of ENG-12"));
        _writes.Next(new LinearWriteAppliedNotStored(Live(NewTitle)));

        var applied = await Retitle();

        Expect.Equal(("applied", "SND-LINEAR-013", NewTitle), (applied.Outcome, applied.Warning, applied.Issue.Title));
        Expect.Equal("The description", applied.Issue.Description);   // why: the edit didn't send it, so Linear's uncleaned text stays out of the answer
    }

    [Fact]
    public async Task A_title_linear_already_holds_is_the_title_the_answer_carries()
    {
        _writes.SetLive(Live(NewTitle));

        var applied = await Retitle();

        Expect.Equal(("applied", true, NewTitle), (applied.Outcome, applied.AlreadyApplied, applied.Issue.Title));
    }

    private async Task<LinearChangeApplied> Retitle()
    {
        var service = new ChangeLinearIssueService(_gate, new FakeLinearWriteScope(), _side, _facts, _writes, new GetLinearIssueService(_facts, new FakeLinearItemLinks(), _gate), new FakeLinearWriteRecorder());
        var request = new ChangeLinearIssueRequest("ENG-12", Fields("""{"title":"Title of ENG-12"}"""), Fields($$"""{"title":"{{NewTitle}}"}"""));

        var result = await service.Handle(request, TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        return result.Value.Applied!;
    }

    private static Dictionary<string, JsonElement> Fields(string json) => JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!;

    private static LinearIssueView Live(string title) => new(
        ExternalId.From("00000000-0000-4000-8000-00000000010c"), LinearIssueKey.Parse("ENG-12").Value, "ENG", title, "Linear's own description", ExternalId.From("00000000-0000-4000-8000-000000000052"), "In Progress",
        ExternalId.From(ViewerId), Priority: 2, Estimate: null, CycleId: null, ProjectId: null, ParentId: null, [], KnownInstants.Epoch);
}
