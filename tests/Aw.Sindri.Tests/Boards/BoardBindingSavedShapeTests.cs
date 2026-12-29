using System.Text;
using Aw.Kernel.Json;
using Aw.Sindri.Core.Events;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// The stored shape of a saved column rule (issue 6782). The texts are main's record as the ledger writes it: EventFactory serializes a
/// payload with AwJson, which writes every property in declaration order, null ones too. Writing the record back must give the same text.
/// </summary>
[Trait("Lane", "unit")]
public sealed class BoardBindingSavedShapeTests
{
    [Theory]
    [InlineData("""{"id":"bnd-1","board":"brd-1","column":"Doing","event":"enter","actionName":null,"filter":null,"workflow":"bug-to-pr","workflowRevision":1,"specHash":"sha256:ab","repo":null,"inputMap":null,"outcomeDestination":null,"revision":1}""", null, null)]
    [InlineData("""{"id":"bnd-1","board":"brd-1","column":"Doing","event":"enter","actionName":null,"filter":null,"workflow":"bug-to-pr","workflowRevision":3,"specHash":"sha256:ab","repo":"app","inputMap":{"title":"card.title"},"outcomeDestination":"In Review","revision":2}""", "app", "In Review")]
    public void An_event_stored_before_columns_had_skills_still_reads(string stored, string? repo, string? destination)
    {
        var read = AwJson.Deserialize<BoardBindingSaved>(Encoding.UTF8.GetBytes(stored), SliceHarness.Json);

        Assert.True(read.IsSuccess, read.IsError ? read.Error.Message : null);
        Assert.Equal(("bug-to-pr", "sha256:ab", repo, destination), (read.Value.Workflow?.Value, read.Value.SpecHash, read.Value.Repo, read.Value.OutcomeDestination));
        Assert.Null(read.Value.Skills);
        Assert.Equal(stored, Encoding.UTF8.GetString(AwJson.Serialize(read.Value, SliceHarness.Json)), StringComparer.Ordinal);
    }
}
