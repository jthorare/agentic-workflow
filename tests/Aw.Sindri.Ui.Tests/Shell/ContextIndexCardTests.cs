using System.Globalization;
using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Shell;

/// <summary>Health's Context index card (#1597): one line per source, so a source that is idle with nothing in it can't hide behind another that is pulling.</summary>
[Lane(TestLane.Unit)]
public sealed class ContextIndexCardTests
{
    private static readonly Uri _api = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();
    private readonly FakeTimeProvider _clock = new(A.Noon);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Linear_at_zero_while_github_pulls_reads_nothing_committed_and_needs_a_look()
    {
        var commit = _clock.GetUtcNow().AddMinutes(-3);
        _server.IndexStatusAnswer = new RouteAnswer(HttpStatusCode.OK,
            $$"""{"sources":[{"source":"github","phase":"live","usable":true,"complete":false,"lastSync":null,"lastCode":null,"pull":"running","records":200,"lastCommit":"{{commit:O}}"},{"source":"linear","phase":"live","usable":false,"complete":false,"lastSync":null,"lastCode":null,"pull":"idle","records":0,"lastCommit":null,"needsLook":true}]}""");
        var card = new ContextIndexCardViewModel(_server, _clock);

        await card.Refresh(_api, Token);

        Assert.Equal(["github: pulling · 200 records · last commit 3 min ago", "linear: idle · 0 records · nothing committed yet"], card.Lines.Select(l => l.Text), StringComparer.Ordinal);
        Assert.Equal("needs a look", card.Word, StringComparer.Ordinal);
    }

    [Fact]
    public async Task The_concepts_follow_the_sources_with_the_share_citing_two_sources_and_what_is_not_labeled_yet()
    {
        var card = await ReadWithConcepts(
            """{"enabled":true,"concepts":101,"multiSource":34,"queued":3,"covered":300,"embedded":550,"pending":12,"coverage":0.5454545454545454,"watermark":8812,"code":null}""",
            Source("github", "running", 200));

        Assert.Equal(
            [
                "github: pulling · 200 records · nothing committed yet",
                "Concepts: 101 · 34 cite 2+ sources (33%)",
                "Waiting for a name: 3 groups",
                "Not in any concept: 250 records (55% covered)",
            ],
            card.Lines.Select(l => l.Text),
            StringComparer.Ordinal);
        Assert.Equal(Labels.CodeIndexOk, card.Word);
        Assert.Equal(new ContextBacklog(550, 562, "550 of 562 records embedded"), card.Backlog);
    }

    [Fact]
    public async Task The_backlog_bar_replaces_the_not_embedded_line_when_both_counts_are_known()
    {
        var card = await ReadWithConcepts(
            """{"enabled":true,"concepts":10,"multiSource":2,"queued":0,"covered":20,"embedded":30,"pending":30,"coverage":0.5,"watermark":1,"code":null}""",
            Source("github", "running", 200));

        Assert.Equal(new ContextBacklog(30, 60, "30 of 60 records embedded"), card.Backlog);
        Assert.True(card.HasBacklog);
        Assert.DoesNotContain(card.Lines, l => l.Text.StartsWith("Not embedded yet", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Without_an_embedded_count_there_is_no_bar_and_the_not_embedded_line_stays()
    {
        var card = await ReadWithConcepts(
            """{"enabled":true,"concepts":10,"multiSource":2,"queued":0,"covered":20,"embedded":null,"pending":30,"coverage":0.5,"watermark":1,"code":null}""",
            Source("github", "running", 200));

        Assert.Null(card.Backlog);
        Assert.False(card.HasBacklog);
        Assert.Contains(card.Lines, l => l.Text == "Not embedded yet: 30 records");
    }

    [Fact]
    public async Task With_no_records_embedded_or_pending_there_is_no_bar()
    {
        var card = await ReadWithConcepts(
            """{"enabled":true,"concepts":0,"multiSource":0,"queued":0,"covered":0,"embedded":0,"pending":0,"coverage":0,"watermark":0,"code":null}""",
            Source("github", "running", 0));

        Assert.Null(card.Backlog);
        Assert.False(card.HasBacklog);
    }

    [Fact]
    public async Task Concepts_that_cannot_be_read_say_so_with_their_code_show_no_counts_and_need_a_look()
    {
        var card = await ReadWithConcepts("""{"enabled":true,"concepts":0,"multiSource":0,"queued":0,"covered":0,"embedded":null,"pending":null,"coverage":0,"watermark":0,"code":"SND-CONTEXT-090"}""", Source("github", "running", 200));

        Assert.Equal("Concepts: can't be read (SND-CONTEXT-090)", card.Lines[^1].Text);
        Assert.Equal(2, card.Lines.Count);
        Assert.Equal(Labels.CodeIndexNeedsLook, card.Word);
    }

    [Fact]
    public async Task Labeling_off_reads_as_one_line_and_none_yet_reads_as_none()
    {
        var off = await ReadWithConcepts("""{"enabled":false}""", Source("github", "running", 200));
        Assert.Equal("Concepts: labeling is off", Assert.Single(off.Lines, l => l.Text.StartsWith("Concepts", StringComparison.Ordinal)).Text);
        Assert.Equal(2, off.Lines.Count);

        var none = await ReadWithConcepts("""{"enabled":true,"concepts":0,"multiSource":0,"queued":0,"covered":0,"embedded":0,"pending":0,"coverage":0,"watermark":0}""", Source("github", "running", 200));
        Assert.Equal(["Concepts: none yet", "Not embedded yet: 0 records", "Waiting for a name: 0 groups", "Not in any concept: 0 records"], none.Lines.Skip(1).Select(l => l.Text), StringComparer.Ordinal);
    }

    [Theory]
    [InlineData(-3d, "SND-CONTEXT-030", " · last run 3 min ago (SND-CONTEXT-030)")]
    [InlineData(-120d, null, " · last run 2 h ago")]
    [InlineData(null, "SND-CONTEXT-030", " · last run (SND-CONTEXT-030)")]
    public async Task The_concepts_line_names_the_last_run_and_its_code_without_needing_a_look(double? minutesAgo, string? code, string expected)
    {
        var lastRun = minutesAgo is { } m ? Json(_clock.GetUtcNow().AddMinutes(m).ToString("O", CultureInfo.InvariantCulture)) : "null";
        var card = await ReadWithConcepts(
            $$"""{"enabled":true,"concepts":0,"multiSource":0,"queued":0,"covered":0,"embedded":0,"pending":0,"coverage":0,"watermark":0,"code":null,"lastRun":{{lastRun}},"lastCode":{{Json(code)}}}""",
            Source("github", "running", 200));

        Assert.Equal("Concepts: none yet" + expected, card.Lines[1].Text);
        Assert.Equal(Labels.CodeIndexOk, card.Word);
    }

    [Fact]
    public async Task A_server_that_sends_the_last_run_shows_it_from_the_spec_shaped_golden()
    {
        _server.IndexStatusAnswer = RouteAnswer.UiScenarios("index-status", "concepts-last-run");
        var card = new ContextIndexCardViewModel(_server, _clock);

        await card.Refresh(_api, Token);

        Assert.Contains(card.Lines, l => l.Text.StartsWith("Concepts: 101 · 34 cite 2+ sources (33%) · last run ", StringComparison.Ordinal) && l.Text.EndsWith(" (SND-CONTEXT-030)", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_server_without_concepts_shows_only_the_sources()
    {
        var card = await Read(Source("github", "running", 200));

        _ = Assert.Single(card.Lines);
    }

    [Fact]
    public async Task A_store_warning_shows_its_detail_and_fix_and_needs_a_look()
    {
        _server.IndexStatusAnswer = new RouteAnswer(HttpStatusCode.OK,
            $$$"""{"sources":[{{{Source("github", "running", 200)}}}],"store":{"state":"warn","detail":"context.db's log is 13.2 GB, 5.5x the 2.4 GB database: a long-running reader keeps it from resetting","fix":"restart Sindri (sindri stop, then sindri) to drop old readers; the log resets at the next checkpoint"}}""");
        var card = new ContextIndexCardViewModel(_server, _clock);

        await card.Refresh(_api, Token);

        Assert.Equal(
            [
                "Store: context.db's log is 13.2 GB, 5.5x the 2.4 GB database: a long-running reader keeps it from resetting",
                "Fix: restart Sindri (sindri stop, then sindri) to drop old readers; the log resets at the next checkpoint",
            ],
            card.Lines.TakeLast(2).Select(l => l.Text),
            StringComparer.Ordinal);
        Assert.Equal(Labels.CodeIndexNeedsLook, card.Word);
    }

    [Fact]
    public async Task A_store_that_cannot_be_read_shows_its_code_and_fix_and_needs_a_look()
    {
        _server.IndexStatusAnswer = new RouteAnswer(HttpStatusCode.OK,
            $$$"""{"sources":[{{{Source("github", "running", 200)}}}],"store":{"state":"fail","detail":"SND-CONTEXT-004: context.db can't be read","fix":"check $AW_SINDRI_HOME/context permissions"}}""");
        var card = new ContextIndexCardViewModel(_server, _clock);

        await card.Refresh(_api, Token);

        Assert.Equal(
            [
                "Store: SND-CONTEXT-004: context.db can't be read",
                "Fix: check $AW_SINDRI_HOME/context permissions",
            ],
            card.Lines.TakeLast(2).Select(l => l.Text),
            StringComparer.Ordinal);
        Assert.Equal(Labels.CodeIndexNeedsLook, card.Word);
    }

    [Fact]
    public async Task A_fine_store_is_one_quiet_line_and_stays_ok()
    {
        _server.IndexStatusAnswer = new RouteAnswer(HttpStatusCode.OK,
            $$$"""{"sources":[{{{Source("github", "running", 200)}}}],"store":{"state":"ok","detail":"context.db 2.4 GB, its log 12.0 MB","fix":null}}""");
        var card = new ContextIndexCardViewModel(_server, _clock);

        await card.Refresh(_api, Token);

        Assert.Equal("Store: context.db 2.4 GB, its log 12.0 MB", card.Lines[^1].Text);
        Assert.DoesNotContain(card.Lines, l => l.Text.StartsWith("Fix:", StringComparison.Ordinal));
        Assert.Equal(Labels.CodeIndexOk, card.Word);
    }

    private async Task<ContextIndexCardViewModel> ReadWithConcepts(string concepts, params string[] sources)
    {
        _server.IndexStatusAnswer = new RouteAnswer(HttpStatusCode.OK, $$"""{"sources":[{{string.Join(',', sources)}}],"concepts":{{concepts}}}""");
        var card = new ContextIndexCardViewModel(_server, _clock);
        await card.Refresh(_api, Token);
        return card;
    }

    private static string Source(string name, string pull, int? records = null, string? lastCommit = null, string? lastCode = null, string? lastError = null, string? lastErrorText = null, string? nextTry = null, bool needsLook = false) =>
        $$"""{"source":"{{name}}","phase":"live","usable":true,"complete":false,"lastSync":null,"lastCode":{{Json(lastCode)}},"pull":"{{pull}}","records":{{(records is { } r ? r.ToString(CultureInfo.InvariantCulture) : "null")}},"lastCommit":{{Json(lastCommit)}},"lastError":{{Json(lastError)}},"lastErrorText":{{Json(lastErrorText)}},"nextTry":{{Json(nextTry)}},"needsLook":{{(needsLook ? "true" : "false")}}}""";

    private static string Json(string? value) => value is null ? "null" : "\"" + value + "\"";

    private async Task<ContextIndexCardViewModel> Read(params string[] sources)
    {
        _server.IndexStatusAnswer = new RouteAnswer(HttpStatusCode.OK, $$"""{"sources":[{{string.Join(',', sources)}}]}""");
        var card = new ContextIndexCardViewModel(_server, _clock);
        await card.Refresh(_api, Token);
        return card;
    }

    [Fact]
    public async Task A_running_source_reads_pulling_with_its_records_and_the_age_of_its_last_commit()
    {
        var card = await Read(Source("github", "running", 200, _clock.GetUtcNow().AddHours(-2).ToString("O", CultureInfo.InvariantCulture)));

        var line = Assert.Single(card.Lines);
        Assert.Equal("github: pulling · 200 records · last commit 2 h ago", line.Text);
        Assert.Equal("Context index: github: pulling · 200 records · last commit 2 h ago", line.Name);
        Assert.Equal((Labels.CodeIndexOk, string.Empty, false), (card.Word, card.Message, card.HasMessage));
    }

    [Fact]
    public async Task A_running_source_with_nothing_yet_is_fine_because_it_just_started()
    {
        var card = await Read(Source("linear", "running", 0));

        Assert.Equal("linear: pulling · 0 records · nothing committed yet", Assert.Single(card.Lines).Text);
        Assert.Equal(Labels.CodeIndexOk, card.Word);
    }

    [Fact]
    public async Task An_idle_source_that_holds_records_is_fine()
    {
        var card = await Read(Source("slack", "idle", 1, _clock.GetUtcNow().AddSeconds(-5).ToString("O", CultureInfo.InvariantCulture)));

        Assert.Equal("slack: idle · 1 record · last commit under a minute ago", Assert.Single(card.Lines).Text);
        Assert.Equal(Labels.CodeIndexOk, card.Word);
    }

    [Fact]
    public async Task An_idle_source_capped_this_round_says_so()
    {
        var card = await Read(Source("github", "idle", 50, _clock.GetUtcNow().AddDays(-4).ToString("O", CultureInfo.InvariantCulture), lastCode: "SND-CONTEXT-059"));

        Assert.Equal("github: idle, at its cap this round · 50 records · last commit 4 d ago", Assert.Single(card.Lines).Text);
    }

    [Theory]
    [InlineData(4, "retrying in 4 min (SND-CONTEXT-041)")]
    [InlineData(0, "retrying in 1 min (SND-CONTEXT-041)")]
    public async Task A_source_in_backoff_says_the_minutes_to_its_retry_and_the_card_needs_a_look(int minutes, string expected)
    {
        var next = _clock.GetUtcNow().AddMinutes(minutes).AddSeconds(30).ToString("O", CultureInfo.InvariantCulture);

        var card = await Read(Source("slack", "backoff", lastError: "SND-CONTEXT-041", nextTry: next, needsLook: true));

        Assert.Equal("slack: " + expected, Assert.Single(card.Lines).Text);
        Assert.Equal(Labels.CodeIndexNeedsLook, card.Word);
    }

    [Fact]
    public async Task A_failed_source_names_its_code_and_what_failed()
    {
        var card = await Read(Source("slack", "failed", 0, lastError: "SND-CONTEXT-041", lastErrorText: "the Slack token was refused", needsLook: true));

        Assert.Equal("slack: failed (SND-CONTEXT-041): the Slack token was refused · 0 records · nothing committed yet", Assert.Single(card.Lines).Text);
        Assert.Equal(Labels.CodeIndexNeedsLook, card.Word);
    }

    [Fact]
    public async Task A_pull_word_this_app_does_not_know_is_shown_as_served()
    {
        var card = await Read(Source("slack", "paused-by-owner"));

        Assert.Equal("slack: paused-by-owner", Assert.Single(card.Lines).Text);
    }

    [Fact]
    public async Task Todays_server_without_the_new_fields_shows_the_phase_and_is_fine()
    {
        _server.IndexStatusAnswer = RouteAnswer.UiScenarios("index-status", "today");
        var card = new ContextIndexCardViewModel(_server, _clock);

        await card.Refresh(_api, Token);

        Assert.Equal(["github: live", "linear: live", "slack: live"], card.Lines.Select(l => l.Text), StringComparer.Ordinal);
        Assert.Equal(Labels.CodeIndexOk, card.Word);
    }

    [Fact]
    public async Task Todays_server_with_no_phase_says_not_started_and_a_code_on_an_unusable_source_needs_a_look()
    {
        var card = await Read(
            """{"source":"slack","phase":null,"usable":false,"complete":false,"lastSync":null,"lastCode":null}""",
            """{"source":"linear","phase":"live","usable":false,"complete":false,"lastSync":null,"lastCode":"SND-CONTEXT-041","needsLook":true}""");

        Assert.Equal(["slack: not started", "linear: live"], card.Lines.Select(l => l.Text), StringComparer.Ordinal);
        Assert.Equal(Labels.CodeIndexNeedsLook, card.Word);
    }

    [Fact]
    public async Task No_sources_says_none_are_set_up_and_has_no_word()
    {
        var card = await Read();

        Assert.Empty(card.Lines);
        Assert.Equal((Labels.ContextIndexNone, true, string.Empty), (card.Message, card.HasMessage, card.Word));
    }

    [Fact]
    public async Task A_read_error_says_it_cant_be_read_and_clears_the_lines()
    {
        _ = await Read(Source("github", "running", 1));
        var card = new ContextIndexCardViewModel(_server, _clock);
        Assert.Equal((Labels.ReadingContextIndex, true), (card.Message, card.HasMessage));
        _server.IndexStatusAnswer = RouteAnswer.Problem(HttpStatusCode.InternalServerError, "SND-API-500", "broken");

        await card.Refresh(_api, Token);

        Assert.Empty(card.Lines);
        Assert.Equal((Labels.ContextIndexUnreadable, string.Empty), (card.Message, card.Word));
    }

    [Fact]
    public void The_heading_and_name_prefix_are_the_cards_own_words()
    {
        var card = new ContextIndexCardViewModel(_server, _clock);

        Assert.Equal(("Context index", "Context index: "), (card.Heading, Labels.ContextIndexNamePrefix));
    }

    [Fact]
    public async Task Health_adds_the_context_index_to_its_headline_when_the_card_needs_a_look()
    {
        var harness = new SystemTestHarness();
        await harness.Show(A.Status() with { Health = new HealthView("healthy", []) });
        harness.Server.IndexStatusAnswer = new RouteAnswer(HttpStatusCode.OK, $$"""{"sources":[{{Source("linear", "idle", 0, needsLook: true)}}]}""");

        await harness.Vm.ContextIndex.Refresh(A.Record().Url, Token);

        Assert.Equal(Labels.CodeIndexNeedsLook, harness.Vm.ContextIndex.Word);
        Assert.Equal("Something needs a look: context index.", harness.Vm.Sentence);
        Assert.True(harness.Vm.ToneWarn);
    }
}
