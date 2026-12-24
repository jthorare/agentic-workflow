using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Tests.Linear;

/// <summary>The since-you-looked card folds to its header on its own (#5256): the count and Mark all seen stay, the fold is remembered, and it touches neither the filters nor the issue list.</summary>
[Lane(TestLane.Unit)]
public sealed class LinearUpdatesCollapseTests
{
    private readonly LinearFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_card_starts_open()
    {
        var work = await _f.Shown(Token);

        Assert.Equal((false, true, Labels.FoldOpen, "Hide updates"), (work.IsStripCollapsed, work.IsStripExpanded, work.StripFoldGlyph, work.StripFoldTip));
    }

    [Fact]
    public async Task Folding_keeps_the_count_and_Mark_all_seen_and_leaves_the_issue_list_alone()
    {
        var work = await _f.Shown(Token);
        var issues = work.Mine.Rows.Select(r => r.Key).ToList();
        var queries = _f.Server.LinearQueries.Count;

        await work.ToggleStrip();

        Assert.Equal((true, false, Labels.FoldFolded, "Show updates"), (work.IsStripCollapsed, work.IsStripExpanded, work.StripFoldGlyph, work.StripFoldTip));
        Assert.Equal((true, true, 2, "Since you last looked, 2 items"), (work.ShowsStrip, work.HasNew, work.NewCount, work.StripName));
        Assert.Equal(issues, work.Mine.Rows.Select(r => r.Key), StringComparer.Ordinal);
        Assert.Equal(queries, _f.Server.LinearQueries.Count);   // a fold reads nothing
    }

    [Fact]
    public async Task A_second_press_opens_the_card_again()
    {
        var work = await _f.Shown(Token);

        await work.ToggleStrip();
        await work.ToggleStrip();

        Assert.Equal((false, false), (work.IsStripCollapsed, (await _f.Prefs.Load(Token)).LinearUpdatesCollapsed));
    }

    [Fact]
    public async Task A_fold_raises_the_properties_the_view_binds()
    {
        var work = await _f.Shown(Token);
        var raised = new List<string?>();
        work.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        await work.ToggleStrip();

        Assert.Equal(["IsStripCollapsed", "IsStripExpanded", "StripFoldGlyph", "StripFoldTip"], raised);
    }

    [Fact]
    public async Task The_fold_is_remembered_in_the_preferences_and_read_back_on_the_next_start()
    {
        var work = await _f.Shown(Token);
        await work.ToggleStrip();

        var next = _f.Work();
        await next.Restore(Token);

        Assert.Equal((true, true), ((await _f.Prefs.Load(Token)).LinearUpdatesCollapsed, next.IsStripCollapsed));
    }

    [Fact]
    public async Task The_fold_keeps_the_other_preferences()
    {
        var work = await _f.Shown(Token);
        await work.MarkAllSeen();
        await _f.Prefs.Flush();
        var before = await _f.Prefs.Load(Token);

        await work.ToggleStrip();

        Assert.Equal(before with { LinearUpdatesCollapsed = true }, await _f.Prefs.Load(Token));
    }

    [Fact]
    public async Task Mark_all_seen_works_while_the_card_is_folded_and_the_fold_stays()
    {
        var work = await _f.Shown(Token);
        await work.ToggleStrip();

        await work.MarkAllSeen();

        var stored = await _f.Prefs.Load(Token);
        Assert.Equal((0, true, true), (work.NewCount, work.IsStripCollapsed, stored.LinearUpdatesCollapsed));
        Assert.NotNull(stored.LinearSince);
    }

    [Fact]
    public async Task Opening_an_issue_and_the_next_read_keep_the_filters_and_the_fold()
    {
        var work = await _f.Shown(Token);
        work.Filter("team").Pick("ENG");
        await work.Reading;
        await work.ToggleStrip();
        var asked = new List<string>();
        work.IssueRequested += (_, e) => asked.Add(e.Key);

        work.RequestIssue("ENG-12");
        await work.Refresh(LinearFixture.Url, Token);

        Assert.Equal(["ENG-12"], asked);
        Assert.Equal(("ENG", true, true), (work.Filter("team").Value, work.HasFilters, work.IsStripCollapsed));
    }

    [Fact]
    public async Task Clearing_the_filters_keeps_the_fold()
    {
        var work = await _f.Shown(Token);
        work.Filter("team").Pick("ENG");
        await work.Reading;
        await work.ToggleStrip();

        work.ClearFilters();
        await work.Reading;

        Assert.Equal((false, true), (work.HasFilters, work.IsStripCollapsed));
    }

    [Fact]
    public void A_preferences_file_from_before_the_fold_reads_as_open()
    {
        var read = PreferencesJson.Read("""{"version":1,"workView":"Linear"}"""u8);

        Assert.Equal((UiPreferences.LinearView, false), (read.WorkView, read.LinearUpdatesCollapsed));
    }

    [Fact]
    public void The_fold_survives_a_write_and_a_read_of_the_preferences_file()
    {
        var written = PreferencesJson.Write(UiPreferences.Defaults with { LinearUpdatesCollapsed = true });

        Assert.True(PreferencesJson.Read(written).LinearUpdatesCollapsed);
        Assert.NotEqual(UiPreferences.Defaults, PreferencesJson.Read(written));
    }
}
