using Aw.Meta.Core.Worktrees;

namespace Aw.Meta.Tests.Worktrees;

public sealed class PorcelainWorktreesTests
{
    private static readonly string _output = string.Join(
        "\n",
        [
            "worktree /home/u/repos/app",
            "HEAD 1111111111111111111111111111111111111111",
            "branch refs/heads/main",
            "",
            "worktree /home/u/repos/aw-wt/feat-x",
            "HEAD 2222222222222222222222222222222222222222",
            "branch refs/heads/feat/x",
            "",
            "worktree /home/u/.aw/meta/gates/7/tree",
            "HEAD 3333333333333333333333333333333333333333",
            "detached",
            "",
            "worktree /home/u/repos/aw-wt/held",
            "HEAD 4444444444444444444444444444444444444444",
            "branch refs/heads/held",
            "locked usb disk",
            "",
            "worktree /home/u/repos/aw-wt/gone",
            "HEAD 5555555555555555555555555555555555555555",
            "branch refs/heads/gone",
            "locked",
            "prunable gitdir file points to non-existent location",
        ]);

    [Fact, Trait("Lane", "unit")]
    public void Each_block_is_a_worktree_and_the_first_is_the_main_one()
    {
        var entries = PorcelainWorktrees.Parse(_output);

        Assert.Equal(["/home/u/repos/app", "/home/u/repos/aw-wt/feat-x", "/home/u/.aw/meta/gates/7/tree", "/home/u/repos/aw-wt/held", "/home/u/repos/aw-wt/gone"], entries.Select(e => e.Path), StringComparer.Ordinal);
        Assert.Equal([true, false, false, false, false], entries.Select(e => e.IsMain));
        Assert.Equal(["main", "feat/x", null, "held", "gone"], entries.Select(e => e.Branch), StringComparer.Ordinal);
        Assert.Equal("2222222222222222222222222222222222222222", entries[1].Head);
    }

    [Fact, Trait("Lane", "unit")]
    public void Locks_and_prunable_entries_are_read()
    {
        var entries = PorcelainWorktrees.Parse(_output);

        Assert.Equal((true, "usb disk", false), (entries[3].Locked, entries[3].LockReason, entries[3].Prunable));
        Assert.Equal((true, null, true), (entries[4].Locked, entries[4].LockReason, entries[4].Prunable));
        Assert.False(entries[1].Locked);
    }

    private static string? Reason(string lockedLine) => Assert.Single(PorcelainWorktrees.Parse("worktree /r\nHEAD abc\nbranch refs/heads/a\n" + lockedLine + "\n")).LockReason;

    // Issue 4604: git prints a reason with a quote, a backslash, a control character or a byte above 127 as a C-quoted string.
    [Theory, Trait("Lane", "unit")]
    [InlineData(@"locked ""k\303\244se queued""", "k\u00e4se queued")]
    [InlineData(@"locked ""say \""hi\"" to c:\\tmp""", @"say ""hi"" to c:\tmp")]
    [InlineData(@"locked ""a\tb\nc""", "a\tb\nc")]
    [InlineData(@"locked ""\a\b\f\r\v""", "\a\b\f\r\v")]
    [InlineData(@"locked ""\360\237\232\200 launch""", "\U0001F680 launch")]
    [InlineData("locked \"k\u00e4se \\\"x\\\"\"", "k\u00e4se \"x\"")]   // core.quotePath=false: the non-ASCII text stays as it is inside the quotes
    public void A_quoted_lock_reason_reads_back_as_typed(string lockedLine, string expected) => Assert.Equal(expected, Reason(lockedLine));

    [Theory, Trait("Lane", "unit")]
    [InlineData("locked usb disk", "usb disk")]
    [InlineData("locked --release", "--release")]
    [InlineData(@"locked c:\303\244", @"c:\303\244")]       // no quotes: not git's quoting
    [InlineData(@"locked ""open", @"""open")]               // no closing quote
    [InlineData(@"locked ""bad \q escape""", @"""bad \q escape""")]
    [InlineData(@"locked ""ends in \""", @"""ends in \""")]   // the closing quote is escaped
    [InlineData(@"locked ""short \7 octal""", @"""short \7 octal""")]
    public void A_reason_that_is_not_a_quoted_string_is_kept_as_git_printed_it(string lockedLine, string expected) => Assert.Equal(expected, Reason(lockedLine));

    [Fact, Trait("Lane", "unit")]
    public void A_worktree_path_is_read_as_printed_because_git_never_quotes_it()
    {
        var entry = Assert.Single(PorcelainWorktrees.Parse("worktree /r/wt \u00e9\"q\nHEAD abc\nbranch refs/heads/a\n"));

        Assert.Equal("/r/wt \u00e9\"q", entry.Path);
    }

    [Fact, Trait("Lane", "unit")]
    public void Windows_line_endings_and_empty_output_are_tolerated()
    {
        Assert.Empty(PorcelainWorktrees.Parse(string.Empty));
        Assert.Equal("a", Assert.Single(PorcelainWorktrees.Parse("worktree /r\r\nHEAD abc\r\nbranch refs/heads/a\r\n")).Branch);
    }
}
