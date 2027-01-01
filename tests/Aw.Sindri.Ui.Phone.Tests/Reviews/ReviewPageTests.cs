using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Phone.Reviews;
using Aw.Sindri.Ui.Phone.Storage;
using Aw.Sindri.Ui.Phone.Tests.Support;

namespace Aw.Sindri.Ui.Phone.Tests.Reviews;

[Lane(TestLane.Unit)]
public sealed class ReviewPageTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("reviews").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void An_answer_that_a_newer_read_overtook_is_dropped() => UiPump.Run(async () =>
    {
        var rig = new ReviewsRig();
        var pull = await rig.Open();
        var hold = rig.Sindri.Hold(ReviewsRig.One);
        var slow = pull.Load();
        rig.Sindri.On(ReviewsRig.One, ReviewsRig.PageOf(1, ReviewsRig.New));
        await pull.Load();
        hold.SetResult();
        await slow;
        Assert.Contains(ReviewsRig.New[..7], pull.Where, StringComparison.Ordinal);
    });

    [Fact]
    public void A_kept_page_shows_at_once_and_sends_nothing_until_the_newest_is_read() => UiPump.Run(async () =>
    {
        var rig = new ReviewsRig();
        await rig.Tab.Load();
        rig.Sindri.On(ReviewsRig.One, ReviewsRig.PageOf(1, ReviewsRig.Old, isCached: true));
        rig.Tab.Panes.Pick("acme/shop#1");
        await rig.Pull.Reload.Run();
        Assert.Equal(["?cached=true"], rig.Sindri.Queries.Distinct(StringComparer.Ordinal), StringComparer.Ordinal);
        Assert.True(rig.Pull.IsGuide);
        Assert.Equal("as of 08:00", rig.Pull.Old);
        Assert.False(rig.Pull.CanSend);

        rig.Sindri.On(ReviewsRig.One, ReviewsRig.PageOf(1, ReviewsRig.Old));
        await rig.Pull.Reload.Run();
        Assert.Null(rig.Pull.Old);
        Assert.True(rig.Pull.CanSend);
    });

    [Fact]
    public void New_commits_are_told_and_the_diff_waits_for_Reload() => UiPump.Run(async () =>
    {
        var rig = new ReviewsRig();
        var pull = await rig.Open();
        var rows = pull.Diff.Rows.ToList();
        rig.Sindri.On(ReviewsRig.List, ReviewsRig.ListOf([ReviewsRig.Row("acme/shop", 1, ReviewsRig.New)]));
        await rig.Tab.Load();
        Assert.Contains("New commits", pull.Old, StringComparison.Ordinal);
        Assert.False(pull.CanSend);
        Assert.Equal(rows, pull.Diff.Rows);
    });

    [Fact]
    public void Viewed_marks_hold_for_their_commit_after_the_app_starts_again() => UiPump.Run(async () =>
    {
        var first = await new ReviewsRig(_folder).Open();
        await first.Diff.Rows.OfType<DiffFileRow>().First().Mark.Run();
        Assert.Equal("1 of 3 files viewed", first.Diff.Count);

        var rig = new ReviewsRig(_folder);
        var again = await rig.Open();
        var file = again.Diff.Rows.OfType<DiffFileRow>().First();
        Assert.True(file is { IsViewed: true, IsOpen: false });

        rig.Sindri.On(ReviewsRig.One, ReviewsRig.PageOf(1, ReviewsRig.New));
        await again.Reload.Run();
        Assert.Equal("0 of 3 files viewed", again.Diff.Count);
    });

    [Fact]
    public void The_marks_of_the_last_50_commits_are_kept_and_go_with_the_computer()
    {
        var store = new ViewedFilesStore(_folder, "studio");
        for (var i = 0; i <= ViewedFilesStore.Most; i++)
        {
            store.Set("acme/shop", i, "sha", ["a.cs"]);
        }

        var read = new ViewedFilesStore(_folder, "studio");
        Assert.Empty(read.Of("acme/shop", 0, "sha"));
        Assert.Equal(["a.cs"], read.Of("acme/shop", 1, "sha"), StringComparer.Ordinal);
        ChatFile.Forget(_folder, "studio");
        Assert.Empty(new ViewedFilesStore(_folder, "studio").Of("acme/shop", 1, "sha"));
    }

    [Fact]
    public void A_mark_file_that_is_broken_reads_as_no_marks()
    {
        new ViewedFilesStore(_folder, "studio").Set("acme/shop", 1, "sha", ["a.cs"]);
        File.WriteAllText(Directory.GetFiles(_folder, "viewed.json", SearchOption.AllDirectories).Single(), "{");
        Assert.Empty(new ViewedFilesStore(_folder, "studio").Of("acme/shop", 1, "sha"));
    }

    [Fact]
    public void A_long_file_shows_200_lines_at_a_time_and_keeps_the_rows_before_the_button() => UiPump.Run(async () =>
    {
        var rig = new ReviewsRig();
        rig.Sindri.On(ReviewsRig.One, ReviewsRig.PageOf(1, ReviewsRig.Old, ReviewsRig.Lines(450)));
        var diff = (await rig.Open()).Diff;
        Assert.Equal(200, LinesIn(diff));
        var before = diff.Rows.TakeWhile(static r => r is not DiffMoreRow).ToList();
        var more = diff.Rows.OfType<DiffMoreRow>().Single();
        Assert.Equal("Show 200 more of 250 lines", more.Text);

        await more.Show.Run();
        Assert.Equal(400, LinesIn(diff));
        Assert.Equal(before, diff.Rows.Take(before.Count));
        await diff.Rows.OfType<DiffMoreRow>().Single().Show.Run();
        Assert.Equal(450, LinesIn(diff));
        Assert.Empty(diff.Rows.OfType<DiffMoreRow>());
    });

    [Fact]
    public void A_file_without_lines_says_why_and_a_group_nobody_reads_is_folded() => UiPump.Run(async () =>
    {
        var diff = (await new ReviewsRig().Open()).Diff;
        Assert.StartsWith("No lines to show", diff.Rows.OfType<DiffNoteRow>().Single().Text, StringComparison.Ordinal);
        Assert.DoesNotContain(diff.Rows.OfType<DiffFileRow>(), static f => string.Equals(f.Path, "lock.json", StringComparison.Ordinal));
        Assert.Equal("Locks, collapsed, 1 file", diff.Rows.OfType<DiffGroupRow>().Last().Spoken);
    });

    [Fact]
    public void A_file_of_the_guide_opens_in_the_diff_also_from_a_folded_group() => UiPump.Run(async () =>
    {
        var rig = new ReviewsRig();
        rig.Sindri.On(ReviewsRig.One, ReviewsRig.PageOf(1, ReviewsRig.Old, guide: """{"source":"rules","model":null,"sections":[{"key":"mustReview","title":"Must review","priority":"high","summary":"Look","folded":false,"paths":["lock.json"],"risks":["risky"]}]}"""));
        var pull = await rig.Open();
        object? brought = null;
        pull.Diff.BringUp = row => brought = row;
        await pull.Guide.Single().Files.Single().Open.Run();
        Assert.True(pull.IsDiff);
        Assert.Equal("lock.json", Assert.IsType<DiffFileRow>(brought).Path);
        Assert.Contains(brought, pull.Diff.Rows);
    });

    [Fact]
    public void A_failed_check_can_be_sent_and_an_empty_panel_says_so() => UiPump.Run(async () =>
    {
        var rig = new ReviewsRig();
        var pull = await rig.Open();
        Assert.Equal("Nothing here.", pull.Panels[1].Note);
        var check = pull.Panels[0].Lines.Single();
        Assert.Equal("fail", check.Chip?.Text);
        await check.Fix!.Run();
        var sheet = Assert.IsType<ReviewFixSheetViewModel>(rig.Tab.Sheet);
        Assert.False(sheet.IsLine);
        rig.Sindri.On(ReviewsRig.Fix, """{"itemId":"ITM-1","posted":true,"postCode":null,"postError":null,"went":"waiting","session":null}""");
        await sheet.SendTask.Run();
        Assert.Contains("\"kind\":\"check\"", rig.Sindri.Sent[^1], StringComparison.Ordinal);
        Assert.Contains("\"sourceId\":\"c1\"", rig.Sindri.Sent[^1], StringComparison.Ordinal);
        Assert.Contains("No session is on feat", sheet.Said, StringComparison.Ordinal);
        Assert.True(rig.Tab.CloseSheet());
    });

    [Fact]
    public void The_doors_lead_to_the_other_tabs() => UiPump.Run(async () =>
    {
        var rig = new ReviewsRig();
        var pull = await rig.Open();
        await pull.StartAgent.Run();
        await pull.AskMate.Run();
        Assert.Equal(["start shop Review the pull request acme/shop#1: Change 1", "mate About the pull request acme/shop#1, Change 1: ", "tab Mate"], rig.Went, StringComparer.Ordinal);
    });

    private static int LinesIn(PhoneDiffViewModel diff) => diff.Rows.OfType<DiffBlockRow>().Sum(static b => b.Lines.Count);
}
