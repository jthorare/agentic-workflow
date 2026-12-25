using System.Net;
using System.Text;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Notices;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.NeedsYou;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.NeedsYou;

/// <summary>Needs you holds what waits for an answer or an action; plain notices and failed runs don't bury a question (issue 5814).</summary>
[Lane(TestLane.Unit)]
public sealed class HomeNoticesTests
{
    private static NeedsYouEntry Row(string id, string kind, NeedsYouUrgency urgency = NeedsYouUrgency.Colour, string subject = "watch.1:1") =>
        new(id, urgency) { Kind = kind, Title = "Ship it?", Subject = new NeedsYouSubject("workflow-run", subject) };

    internal static NeedsYouEntry Notice(int minutes) =>
        Row(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"workflow-notify:watch@1:{minutes}:notify"), "workflow-notify", NeedsYouUrgency.Pulse) with { Since = A.Noon.AddMinutes(minutes) };

    [Fact]
    public async Task Clear_all_names_the_notices_listed_when_pressed_in_one_request()
    {
        var answer = new TaskCompletionSource<string>();
        List<IReadOnlyList<ShownNotice>> sent = [];
        var notices = new NoticesViewModel(TimeProvider.System, shown =>
        {
            sent.Add(shown);
            return answer.Task;
        });
        notices.Update([.. Enumerable.Range(1, 7).Select(Notice)]);
        Assert.Equal((7, 5, true), (notices.Count, notices.Rows.Count, notices.HasOverflow));
        Assert.Equal("Clear all 7", notices.ClearAllText);
        Assert.Equal(Notice(7).Id, notices.Rows[0].Id);   // newest first

        var clearing = notices.ClearAll();
        notices.Update([.. Enumerable.Range(1, 8).Select(Notice)]);   // one arrives while the clear is on its way
        await notices.ClearAll();                                     // and a second press does nothing
        answer.SetResult("");
        await clearing;

        var shown = Assert.Single(sent);
        Assert.Equal(7, shown.Count);
        Assert.DoesNotContain(shown, static n => n.Id == Notice(8).Id);
        Assert.True(notices.CanClear);
    }

    [Fact]
    public void Home_heads_a_workflows_failed_runs_with_their_count()
    {
        var list = new NeedsYouViewModel(new Preferences(new InMemoryPreferencesStore()), new StillMotion(), TimeProvider.System);

        list.Update(new NeedsYouFeed([Row("run-failed:watch@1:2", "run-failed", subject: "watch.1:2"), Row("run-failed:watch@1:1", "run-failed"), Row("run-failed:digest@1:1", "run-failed", subject: "digest.1:1")], ""));

        Assert.Equal(["watch · 2 failed runs", "", "digest · 1 failed run"], list.Rows.Select(static r => r.GroupHeading), StringComparer.Ordinal);
    }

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
