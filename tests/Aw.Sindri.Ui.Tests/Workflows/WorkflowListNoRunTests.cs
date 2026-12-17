using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Workflows;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>
/// #5227 list row: "never ran", "no run scheduled" and "history unavailable" are three different things, each said in words in its own cell, and a failed last run is in the row's
/// words (the chip and the accessible name), not only in the strip's red bar. Manual and scheduled rows are served together. The clock is 2026-01-01 00:05 UTC.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class WorkflowListNoRunTests
{
    private readonly WorkflowsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string At(TimeSpan before) => (Now - before).ToString("O", System.Globalization.CultureInfo.InvariantCulture);

    // history: true sends "recent" (empty when runs is 0), false leaves the field out, as a Sindri without run history does.
    private static JsonObject Row(string slug, string trigger, int? active = 1, bool? paused = null, string? last = null, string? nextAt = null, int runs = 0, bool history = true)
    {
        var row = new JsonObject
        {
            ["slug"] = slug,
            ["name"] = slug,
            ["activeRevision"] = active,
            ["latestRevision"] = 1,
            ["changedBy"] = "owner",
            ["changedAt"] = At(TimeSpan.FromDays(3)),
            ["trigger"] = trigger,
            ["paused"] = paused,
            ["nextRunAt"] = nextAt,
        };
        if (last is not null)
        {
            row["lastRun"] = new JsonObject { ["run"] = slug + "@1:" + runs.ToString(System.Globalization.CultureInfo.InvariantCulture), ["status"] = last, ["at"] = At(TimeSpan.FromMinutes(3)) };
        }

        if (history)
        {
            var recent = new JsonArray();
            for (var i = 0; i < runs; i++)
            {
                recent.Add(new JsonObject { ["run"] = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{slug}@1:{runs - i}"), ["status"] = i == 0 ? last : "succeeded", ["startedAt"] = At(TimeSpan.FromMinutes(3 + (20 * i))), ["seconds"] = 10 });
            }

            row["recent"] = recent;
        }

        return row;
    }

    private async Task<WorkflowsPageViewModel> Serve(params JsonObject[] rows)
    {
        _f.ServeList(new JsonObject { ["workflows"] = new JsonArray([.. rows.Cast<JsonNode?>()]) });
        return await _f.Shown(Token);
    }

    private static WorkflowRowViewModel Of(WorkflowsPageViewModel page, string slug) => page.Rows.Single(r => string.Equals(r.Slug, slug, StringComparison.Ordinal));

    [Fact]
    public async Task Manual_and_scheduled_rows_together_each_say_their_last_run_and_their_next_run_in_words()
    {
        var page = await Serve(
            Row("flaky", "By hand", last: "failed", runs: 4),   // active, by hand, last run failed
            Row("nightly", "Every night 2:00", last: "failed", nextAt: At(-TimeSpan.FromHours(2)), runs: 2),   // active schedule, last run failed
            Row("sum", "Every 20 min", last: "succeeded", nextAt: At(-TimeSpan.FromMinutes(18)), runs: 3),
            Row("fresh", "By hand"),
            Row("digest", "Every day 8:00", active: null),
            Row("gate", "Every night 2:00", active: null, paused: true),
            Row("stuck", "Every day 8:00"));   // an active schedule Sindri gave no next tick for

        var (flaky, nightly, sum) = (Of(page, "flaky"), Of(page, "nightly"), Of(page, "sum"));
        Assert.Equal(("Failed 3m ago", "error", string.Empty, "No schedule"), (flaky.LastRunText, flaky.LastRunToneWord, flaky.NextRunText, flaky.NextRunNote));
        Assert.Equal(("Failed 3m ago", "error", "2:05", string.Empty, false), (nightly.LastRunText, nightly.LastRunToneWord, nightly.NextRunText, nightly.NextRunNote, nightly.ShowsNextRunNote));
        Assert.Equal(("Succeeded 3m ago", "0:23", string.Empty), (sum.LastRunText, sum.NextRunText, sum.NextRunNote));
        Assert.Equal((true, true), (flaky.StateIsOk && flaky.NeedsLook, nightly.StateIsOk && nightly.NeedsLook));   // active, and the failed run still puts it under "Needs a look"
        Assert.Equal(["No schedule", "None while off", "None while paused", "None scheduled"], new[] { "fresh", "digest", "gate", "stuck" }.Select(s => Of(page, s).NextRunNote), StringComparer.Ordinal);
        Assert.All(page.Rows, row => Assert.True(row.NextRunText.Length > 0 ^ row.ShowsNextRunNote, row.Slug + ": the Next run cell is a time or a reason, never blank and never both"));
    }

    [Fact]
    public async Task Never_ran_and_history_unavailable_are_different_words_in_different_cells()
    {
        var page = await Serve(
            Row("fresh", "By hand"),   // Sindri answered: no runs
            Row("legacy", "By hand", history: false),   // Sindri sent no history at all
            Row("ran", "By hand", last: "succeeded", runs: 2),
            Row("ran-legacy", "By hand", last: "succeeded", history: false));   // a last run, but no history

        var (fresh, legacy, ran, ranLegacy) = (Of(page, "fresh"), Of(page, "legacy"), Of(page, "ran"), Of(page, "ran-legacy"));
        Assert.Equal((true, "Never ran", true, false, string.Empty), (fresh.NeverRan, fresh.LastRunNote, fresh.ShowsLastRunNote, fresh.IsHistoryUnavailable, fresh.HistoryText));
        Assert.Equal((false, string.Empty, false, true, "History unavailable"), (legacy.NeverRan, legacy.LastRunNote, legacy.ShowsLastRunNote, legacy.IsHistoryUnavailable, legacy.HistoryText));
        Assert.Equal((false, string.Empty, false, string.Empty), (ran.NeverRan, ran.LastRunNote, ran.IsHistoryUnavailable, ran.HistoryText));
        Assert.Equal(("Succeeded 3m ago", string.Empty, true), (ranLegacy.LastRunText, ranLegacy.LastRunNote, ranLegacy.IsHistoryUnavailable));
        Assert.NotNull(legacy.HistoryTip);
        Assert.Null(fresh.HistoryTip);
    }

    [Fact]
    public async Task The_strip_draws_no_slots_for_a_workflow_that_never_ran_or_has_no_history_and_ten_for_one_that_ran()
    {
        var page = await Serve(Row("fresh", "By hand"), Row("legacy", "By hand", history: false), Row("ran", "By hand", last: "failed", runs: 2));

        Assert.Empty(Of(page, "fresh").StripShown);
        Assert.Empty(Of(page, "legacy").StripShown);
        Assert.Equal(["empty", "empty", "empty", "empty", "empty", "empty", "empty", "empty", "succeeded", "failed"], Of(page, "ran").StripShown.Select(b => b.Kind), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_paused_workflow_that_never_ran_keeps_its_Paused_chip_and_no_Never_ran_words_beside_it()
    {
        var page = await Serve(Row("gate", "Every night 2:00", active: null, paused: true));

        var gate = Of(page, "gate");
        Assert.Equal(("Paused", true, false), (gate.LastRunText, gate.NeverRan, gate.ShowsLastRunNote));
    }

    [Fact]
    public async Task The_rows_accessible_name_says_the_failed_run_the_next_run_and_missing_history()
    {
        var page = await Serve(
            Row("flaky", "By hand", last: "failed", runs: 1),
            Row("nightly", "Every night 2:00", last: "succeeded", nextAt: At(-TimeSpan.FromHours(2)), runs: 1),
            Row("fresh", "By hand"),
            Row("legacy", "By hand", history: false));

        Assert.EndsWith(", last run failed 3m ago, next run: no schedule", Of(page, "flaky").Name, StringComparison.Ordinal);
        Assert.EndsWith(", last run succeeded 3m ago, next run 2:05", Of(page, "nightly").Name, StringComparison.Ordinal);
        Assert.EndsWith(", never ran, next run: no schedule", Of(page, "fresh").Name, StringComparison.Ordinal);
        Assert.EndsWith(", next run: no schedule, history unavailable", Of(page, "legacy").Name, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_row_from_a_Sindri_that_sent_no_trigger_gives_no_reason_it_could_not_back()
    {
        var row = Row("old", "By hand", history: false);
        row["trigger"] = null;
        var page = await Serve(row);

        Assert.Equal((string.Empty, string.Empty, false), (page.Rows[0].NextRunText, page.Rows[0].NextRunNote, page.Rows[0].ShowsNextRunNote));
    }
}
