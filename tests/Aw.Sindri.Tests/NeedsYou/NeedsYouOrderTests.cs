using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.NeedsYou;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.NeedsYou;

/// <summary>The order of the human's list: urgency, then since, then id (P4 plan §1.3).</summary>
[Lane(TestLane.Unit)]
public sealed class NeedsYouOrderTests
{
    private static readonly DateTimeOffset _t = KnownInstants.Epoch;

    [Fact]
    public void Needs_you_orders_by_urgency_then_since_then_id()
    {
        var calm = Row("decision:DEC-" + new string('1', 32), Urgency.Calm, _t);
        var colourLate = Row("decision:DEC-" + new string('2', 32), Urgency.Colour, _t.AddMinutes(5));
        var colourEarly = Row("decision:DEC-" + new string('3', 32), Urgency.Colour, _t);
        var pulseB = Row("decision:DEC-" + new string('b', 32), Urgency.Pulse, _t.AddHours(1));
        var pulseA = Row("decision:DEC-" + new string('a', 32), Urgency.Pulse, _t.AddHours(1));

        var sorted = NeedsYouOrder.Sort([calm, colourLate, pulseB, colourEarly, pulseA]);

        Expect.Sequence([pulseA, pulseB, colourEarly, colourLate, calm], sorted);
    }

    [Fact]
    public void Questions_come_first_newest_first_and_failed_runs_group_by_workflow()
    {
        var connection = Waiting("connection:linear:work", NeedsYouKind.Connection, "linear", 1);
        var oldQuestion = Waiting("question:a@1:1:ask", NeedsYouKind.Question, "a.1:1", 2);
        var newQuestion = Waiting("question:a@1:2:ask", NeedsYouKind.Question, "a.1:2", 9);
        var digestOld = Waiting("run-failed:digest@1:1", NeedsYouKind.RunFailed, "digest.1:1", 3);
        var watchNewest = Waiting("run-failed:watch@1:2", NeedsYouKind.RunFailed, "watch.1:2", 8);
        var digestNew = Waiting("run-failed:digest@1:2", NeedsYouKind.RunFailed, "digest.1:2", 7);
        var watchOld = Waiting("run-failed:watch@1:1", NeedsYouKind.RunFailed, "watch.1:1", 4);

        var sorted = NeedsYouOrder.Sort([digestOld, connection, oldQuestion, watchOld, newQuestion, digestNew, watchNewest]);

        Expect.Sequence([newQuestion, oldQuestion, connection, watchNewest, watchOld, digestNew, digestOld], sorted);
    }

    private static NeedsYouRow Waiting(string id, NeedsYouKind kind, string subject, int minutes) =>
        Row(id, Urgency.Colour, _t.AddMinutes(minutes)) with { Kind = kind, Subject = new NeedsYouSubject(SubjectKind.WorkflowRun, SubjectId.From(subject)) };

    [Fact]
    public void Compare_is_zero_for_the_same_row_and_antisymmetric()
    {
        var a = Row("decision:DEC-" + new string('a', 32), Urgency.Pulse, _t);
        var b = Row("decision:DEC-" + new string('b', 32), Urgency.Pulse, _t);

        Expect.Equal(0, NeedsYouOrder.Compare(a, a));
        Expect.True(NeedsYouOrder.Compare(a, b) < 0 && NeedsYouOrder.Compare(b, a) > 0);
    }

    private static NeedsYouRow Row(string id, Urgency urgency, DateTimeOffset since) =>
        A.NeedsYouRow().Urgent(urgency, since).Build() with { Id = NeedsYouRowId.From(id) };
}
