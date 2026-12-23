using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.NeedsYou;
using Aw.Sindri.Ui.ViewModels.Shell;

namespace Aw.Sindri.Ui.Tests.NeedsYou;

/// <summary>Needs you holds what waits for an answer or an action; plain notices and failed runs don't bury a question (issue 5814).</summary>
[Lane(TestLane.Unit)]
public sealed class HomeNoticesTests
{
    private static NeedsYouEntry Row(string id, string kind, NeedsYouUrgency urgency = NeedsYouUrgency.Colour, string subject = "watch.1:1") =>
        new(id, urgency) { Kind = kind, Title = "Ship it?", Subject = new NeedsYouSubject("workflow-run", subject) };

    [Fact]
    public void A_question_is_not_named_as_failed()
    {
        var row = new NeedsYouSeenViewModel(new Preferences(new InMemoryPreferencesStore()), new StillMotion(), TimeProvider.System);
        row.Update([Row("question:watch@1:1:ask", "question")], ["question:watch@1:1:ask"]);

        Assert.StartsWith("needs your answer, ", Assert.Single(row.Rows).AccessibleName, StringComparison.Ordinal);
    }

    [Fact]
    public void Failed_runs_are_headed_by_their_workflow_in_the_order_served()
    {
        NeedsYouEntry[] rows =
        [
            Row("run-failed:watch@1:2", "run-failed", subject: "watch.1:2"),
            Row("run-failed:watch@1:1", "run-failed", subject: "watch.1:1"),
            Row("run-failed:digest@1:1", "run-failed", subject: "digest.1:1"),
        ];

        var groups = NeedsYouGrouping.Split(rows, static r => r);

        Assert.Equal(["watch · failed runs", "digest · failed runs"], groups.Select(static g => g.Heading), StringComparer.Ordinal);
        Assert.Equal([2, 1], groups.Select(static g => g.Rows.Count));
    }
}
