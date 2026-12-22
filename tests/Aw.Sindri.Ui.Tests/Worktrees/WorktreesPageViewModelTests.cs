using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Worktrees;

namespace Aw.Sindri.Ui.Tests.Worktrees;

/// <summary>The Worktrees page's list (boards PR 4, D13): the rows in words, the empty and failed states, disk use and the cap when served, and Open in Rex off without a bound session.</summary>
[Lane(TestLane.Unit)]
public sealed class WorktreesPageViewModelTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<WorktreesPageViewModel> Shown()
    {
        var page = new WorktreesPageViewModel(_server);
        await page.Refresh(_url, Token);
        return page;
    }

    [Fact]
    public async Task An_empty_list_shows_the_empty_text()
    {
        var page = await Shown();

        Assert.Equal((true, Labels.WorktreesEmpty, "0 worktrees", false), (page.IsEmpty, page.EmptyText, page.Head, page.IsReading));
        Assert.Empty(page.Rows);
        Assert.Equal((false, false, false), (page.HasDisk, page.HasCap, page.HasError));
    }

    [Theory]
    [InlineData(3, 0, "3 worktrees")]
    [InlineData(1, 0, "1 worktree")]
    [InlineData(3, 1, "3 tracked · 1 untracked")]
    [InlineData(0, 2, "0 tracked · 2 untracked")]
    public async Task The_head_counts_tracked_and_untracked_worktrees_apart(int tracked, int untracked, string head)
    {
        _server.SeedWorktrees([
            .. Enumerable.Range(0, tracked).Select(static i => (char)('a' + i)).Select(static c => Wt.Tracked("wt_" + c, "feat/" + c)),
            .. Enumerable.Range(0, untracked).Select(static i => (char)('a' + i)).Select(static c => Wt.Orphan("spike-" + c)),
        ]);

        var page = await Shown();

        Assert.Equal(head, page.Head);
    }

    [Fact]
    public async Task A_worktree_the_server_could_not_read_says_so_on_its_dirty_badge()
    {
        _server.SeedWorktrees(Wt.Tracked("wt_a", "slow", dirty: true) with { NotRead = true }, Wt.Tracked("wt_b", "edited", dirty: true));

        var page = await Shown();

        Assert.Equal(["Couldn't check", "Uncommitted changes"], page.Rows.Select(static r => r.DirtyText), StringComparer.Ordinal);
        Assert.Equal([true, true], page.Rows.Select(static r => r.IsDirty));
        Assert.Contains("Couldn't check", page.Rows[0].AccessibleName, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_row_that_was_not_read_explains_itself_and_a_row_that_was_read_does_not()
    {
        _server.SeedWorktrees(Wt.Tracked("wt_a", "slow", dirty: true) with { NotRead = true }, Wt.Tracked("wt_b", "edited", dirty: true));

        var page = await Shown();

        Assert.Equal("Git took too long, so we don't know if this tree has changes.", page.Rows[0].DirtyTip);
        Assert.Null(page.Rows[1].DirtyTip);
    }

    [Theory]
    [InlineData(0, "")]
    [InlineData(1, "1 of 2 worktrees couldn't be checked.")]
    [InlineData(2, "2 of 3 worktrees couldn't be checked.")]
    public async Task The_page_says_once_how_many_worktrees_were_not_read(int unread, string line)
    {
        _server.SeedWorktrees([Wt.Tracked("wt_z", "read"), .. Enumerable.Range(0, unread).Select(static i => (char)('a' + i)).Select(static c => Wt.Tracked("wt_" + c, "slow/" + c, dirty: true) with { NotRead = true })]);

        var page = await Shown();

        Assert.Equal((line, unread > 0), (page.NotReadText, page.HasNotRead));
    }

    [Fact]
    public async Task Try_again_says_it_is_reading_and_the_line_goes_when_every_worktree_was_read()
    {
        _server.SeedWorktrees(Wt.Tracked("wt_a", "slow", dirty: true) with { NotRead = true });
        var page = await Shown();
        _server.SeedWorktrees(Wt.Tracked("wt_a", "slow"));
        List<string> words = [];
        page.PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(page.RetryText), StringComparison.Ordinal))
            {
                words.Add(page.RetryText);
            }
        };

        await page.Retry(Token);

        Assert.Equal([Labels.ReadingWorktrees, Labels.TryAgain], words, StringComparer.Ordinal);
        Assert.Equal((string.Empty, false), (page.NotReadText, page.HasNotRead));
        Assert.False(Assert.Single(page.Rows).IsDirty);
    }

    [Fact]
    public async Task The_line_names_the_repos_whose_untracked_worktrees_are_missing()
    {
        _server.SeedWorktrees(Wt.Tracked("wt_a", "read"));
        _server.UntrackedNotRead = ["aw", "other"];

        var page = await Shown();

        Assert.Equal("The untracked worktrees of aw and other are missing from this list: git took too long.", page.NotReadText);
    }

    [Fact]
    public async Task Try_again_reads_only_what_was_not_checked_and_keeps_every_other_row()
    {
        _server.WorktreeCap = 12;
        _server.UntrackedNotRead = ["aw"];
        _server.SeedWorktrees(Wt.Tracked("wt_a", "good"), Wt.Tracked("wt_b", "slow", dirty: true) with { NotRead = true }, Wt.Tracked("wt_c", "gone", dirty: true) with { NotRead = true }, Wt.Tracked("wt_d", "asking"));
        var page = await Shown();
        page.Rows[3].AskRemove();
        _server.UntrackedNotRead = [];
        _server.SeedWorktrees(Wt.Tracked("wt_a", "good", dirty: true), Wt.Tracked("wt_b", "slow"), Wt.Orphan("scratch"));

        await page.Retry(Token);

        Assert.Equal(["list", "list wt_b,wt_c | aw"], _server.WorktreeCallLog, StringComparer.Ordinal);
        Assert.Equal(["good", "slow", "asking", "scratch"], page.Rows.Select(static r => r.TitleText), StringComparer.Ordinal);
        Assert.Equal([false, false, false, false], page.Rows.Select(static r => r.IsDirty));
        Assert.Equal((true, "3 tracked · 1 untracked", string.Empty, true), (page.Rows[2].IsConfirming, page.Head, page.NotReadText, page.HasCap));
    }

    [Fact]
    public async Task A_second_try_that_fails_keeps_the_rows_and_the_next_one_reads_the_whole_list()
    {
        _server.SeedWorktrees(Wt.Tracked("wt_a", "slow", dirty: true) with { NotRead = true });
        var page = await Shown();
        _server.ListWorktreesError = new Error("SND-UI-002", ErrorKind.Unavailable, "no answer");

        await page.Retry(Token);

        Assert.Equal((1, true, false), (page.Rows.Count, page.ShowRetry, page.HasNotRead));
        _server.ListWorktreesError = null;
        await page.Retry(Token);
        Assert.Equal(["list", "list wt_a | ", "list"], _server.WorktreeCallLog, StringComparer.Ordinal);
    }

    [Fact]
    public async Task The_page_lists_tracked_worktrees_then_the_ones_nobody_tracks()
    {
        _server.SeedWorktrees(Wt.Tracked("wt_a", "boards/ui", dirty: true), Wt.Tracked("wt_b", "fix/done", reclaimable: true), Wt.Orphan("scratch"));

        var page = await Shown();

        Assert.Equal("2 tracked · 1 untracked", page.Head);
        Assert.Equal(("boards/ui", "aw", "/wt/boards/ui", "Tracked · git", true, false, true), Words(page.Rows[0]));
        Assert.Equal(("fix/done", "aw", "/wt/fix/done", "Tracked · git", false, true, true), Words(page.Rows[1]));
        Assert.Equal(("scratch", "aw", "/repos/aw/.claude/worktrees/scratch", "Untracked · .claude/worktrees", false, false, false), Words(page.Rows[2]));
        Assert.False(page.IsEmpty);
    }

    [Fact]
    public async Task A_rows_summary_names_the_branch_repo_kind_state_and_path()
    {
        _server.SeedWorktrees(Wt.Tracked("wt_a", "boards/ui", dirty: true) with { PrState = "open", DiskBytes = 1_258_291 });

        var row = Assert.Single((await Shown()).Rows);

        Assert.Equal("boards/ui, aw, Tracked · git, Uncommitted changes, PR open, 1.2 MB, /wt/boards/ui", row.AccessibleName);
        Assert.Equal((true, "PR open", true, "1.2 MB"), (row.HasPr, row.PrText, row.HasSize, row.SizeText));
    }

    [Fact]
    public async Task Disk_use_is_the_sum_of_the_served_sizes_and_hides_when_none_is_served()
    {
        _server.SeedWorktrees(Wt.Tracked("wt_a", "one") with { DiskBytes = 1_048_576 }, Wt.Tracked("wt_b", "two") with { DiskBytes = 2_097_152 }, Wt.Orphan("scratch"));
        var page = await Shown();
        Assert.Equal((true, "Disk use 3 MB"), (page.HasDisk, page.DiskText));

        _server.SeedWorktrees(Wt.Tracked("wt_a", "one"));
        await page.Refresh(_url, Token);

        Assert.Equal((false, string.Empty, false), (page.HasDisk, page.DiskText, page.Rows[0].HasSize));
    }

    [Fact]
    public async Task The_cap_banner_shows_each_repo_against_a_served_cap_and_says_when_one_is_full()
    {
        _server.WorktreeCap = 2;
        _server.SeedWorktrees(Wt.Tracked("wt_a", "one"), Wt.Tracked("wt_b", "two"), Wt.Tracked("wt_c", "three", repo: "web"), Wt.Orphan("scratch"));

        var page = await Shown();

        Assert.Equal((true, true), (page.HasCap, page.IsAtCap));
        Assert.Equal("Active worktrees: aw 2/2 · web 1/2. A full repo can't take a new one: remove or sweep first.", page.CapText);
    }

    [Fact]
    public async Task No_cap_banner_shows_when_the_answer_carries_no_cap()
    {
        _server.SeedWorktrees(Wt.Tracked("wt_a", "one"));

        var page = await Shown();

        Assert.Equal((false, false, string.Empty), (page.HasCap, page.IsAtCap, page.CapText));
    }

    [Fact]
    public async Task A_cap_not_reached_shows_the_count_without_the_warning()
    {
        _server.WorktreeCap = 12;
        _server.SeedWorktrees(Wt.Tracked("wt_a", "one"));

        var page = await Shown();

        Assert.Equal((true, false, "Active worktrees: aw 1/12"), (page.HasCap, page.IsAtCap, page.CapText));
    }

    [Fact]
    public async Task A_tracked_worktree_whose_folder_is_gone_does_not_count_against_the_cap()
    {
        _server.WorktreeCap = 12;
        _server.SeedWorktrees([.. Enumerable.Range(0, 12).Select(static i => (char)('a' + i)).Select(static c => Wt.Tracked("wt_" + c, "feat/" + c) with { Missing = c == 'a' })]);

        var page = await Shown();

        Assert.Equal((true, false, "Active worktrees: aw 11/12"), (page.HasCap, page.IsAtCap, page.CapText));   // 'worktree create' counts 11 too and still makes a tree
    }

    [Fact]
    public async Task Open_in_Rex_is_off_without_a_bound_session_and_opens_the_bound_one()
    {
        _server.SeedWorktrees(Wt.Tracked("wt_a", "free"), Wt.Tracked("wt_b", "held") with { Session = "claude-code/s1" });
        var opened = new List<string>();
        var page = new WorktreesPageViewModel(_server) { OpenSession = opened.Add };
        await page.Refresh(_url, Token);
        var (free, held) = (page.Rows[0], page.Rows[1]);

        free.OpenInRex();
        held.OpenInRex();

        Assert.Equal((false, Labels.WorktreeNoSession, "Open in Rex free. No session is bound to this worktree"), (free.CanOpenInRex, free.OpenInRexTip, free.OpenInRexName));
        Assert.Equal((true, null, "Open in Rex held"), (held.CanOpenInRex, held.OpenInRexTip, held.OpenInRexName));
        Assert.Equal(["claude-code/s1"], opened);
    }

    [Fact]
    public async Task A_failed_first_read_shows_the_failed_text_and_Try_again()
    {
        _server.ListWorktreesError = new Error("SND-UI-002", ErrorKind.Unavailable, "no answer");
        var gate = _server.ListWorktreesGate = new TaskCompletionSource();
        var page = new WorktreesPageViewModel(_server);

        var read = page.Refresh(_url, Token);

        Assert.True(page.IsReading);
        Assert.Equal(Labels.ReadingWorktrees, page.ReadingText);
        gate.SetResult();
        await read;
        Assert.Equal((false, true, true, false), (page.IsReading, page.IsFailed, page.ShowRetry, page.IsEmpty));
        Assert.Equal("Couldn't read the worktrees just now. No answer · SND-UI-002", page.FailedText);

        _server.ListWorktreesError = null;
        _server.SeedWorktrees(Wt.Tracked("wt_a", "one"));
        await page.Retry(Token);

        Assert.Equal((1, false, false, string.Empty), (page.Rows.Count, page.IsFailed, page.ShowRetry, page.FailedText));
    }

    [Fact]
    public async Task A_failed_reread_keeps_the_last_good_rows_under_the_failed_text()
    {
        _server.SeedWorktrees(Wt.Tracked("wt_a", "one"));
        var page = await Shown();
        _server.ListWorktreesError = new Error("SND-UI-002", ErrorKind.Unavailable, "no answer");

        await page.Refresh(_url, Token);

        Assert.Equal((1, false, true), (page.Rows.Count, page.IsFailed, page.ShowRetry));
    }

    [Fact]
    public async Task The_page_reads_only_while_it_is_shown()
    {
        var page = new WorktreesPageViewModel(_server);

        await page.Connected(_url, Token);
        Assert.Empty(_server.WorktreeCallLog);

        page.SetShown(shown: true);
        await page.CatchUp;
        await page.Connected(_url, Token);

        Assert.Equal(["list", "list"], _server.WorktreeCallLog);
    }

    private static (string Title, string Repo, string Path, string Kind, bool Dirty, bool Reclaimable, bool CanRemove) Words(WorktreeRowViewModel row) =>
        (row.TitleText, row.RepoText, row.PathText, row.KindText, row.IsDirty, row.IsReclaimable, row.CanRemove);
}
