using Aw.CodeIndex.Core.Values;
using Xunit;

namespace Aw.CodeIndex.Testing;

/// <summary>The <see cref="Core.Ports.IRepoDiff"/> contract (issue 4928), run against the in-memory fake and against git on a temp repo.</summary>
public abstract class RepoDiffContract
{
    private static readonly RepoLayout _before = new RepoLayout().File("src/A.cs", "a\nb\nc\n").File("src/Gone.cs", "gone\n").File("src/Same.cs", "same\n");
    private static readonly RepoLayout _after = new RepoLayout().File("src/A.cs", "a\nB\nc\nd\n").File("src/New.cs", "one\ntwo\n").File("src/Same.cs", "same\n");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Makes the implementation hold <paramref name="before"/> as the default branch's tip and <paramref name="after"/> as HEAD, a branch off it.</summary>
    /// <param name="before">The base commit's tree.</param>
    /// <param name="after">The head commit's tree.</param>
    /// <returns>The implementation and its commits.</returns>
    protected abstract ArrangedDiff Arrange(RepoLayout before, RepoLayout after);

    /// <summary>The changes list every changed file in path order with the head lines it adds; a deleted file is marked and an unchanged one left out.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Changes_list_the_head_lines_a_branch_adds_from_the_merge_base()
    {
        using var arranged = Arrange(_before, _after);

        var changes = Ok(await arranged.Diff.Changes(arranged.Path, "main", headRef: null, Token));

        Expect.That(changes.Base == arranged.Base && changes.Head == arranged.Head, "the diff runs from the merge base to the head");
        Expect.That(changes.Files.Select(f => f.Path).SequenceEqual(["src/A.cs", "src/Gone.cs", "src/New.cs"], StringComparer.Ordinal), "the changed files in path order, the unchanged one left out");
        Expect.That(changes.Files[0] is { Deleted: false } edited && edited.AddedLines.SequenceEqual([2, 4]), "an edited file adds the rewritten and the appended line");
        Expect.That(changes.Files[1] is { Deleted: true, AddedLines.Count: 0 }, "a deleted file is marked and adds nothing");
        Expect.That(changes.Files[2].AddedLines.SequenceEqual([1, 2]), "a new file adds every line");
    }

    /// <summary>With no base named, the first default branch ref is the base.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task With_no_base_the_default_branch_is_the_base()
    {
        using var arranged = Arrange(_before, _after);

        var changes = Ok(await arranged.Diff.Changes(arranged.Path, baseRef: null, headRef: null, Token));

        Expect.That(changes.Base == arranged.Base, "the default branch's tip is the merge base");
    }

    /// <summary>A file reads at a commit; a file the commit lacks reads as null.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Text_reads_a_file_at_a_commit_and_null_where_it_is_missing()
    {
        using var arranged = Arrange(_before, _after);

        Expect.That(Ok(await arranged.Diff.Text(arranged.Path, arranged.Head, "src/New.cs", Token)) == "one\ntwo\n", "the head's text");
        Expect.That(Ok(await arranged.Diff.Text(arranged.Path, arranged.Base, "src/New.cs", Token)) is null, "the base has no such file");
    }

    /// <summary>A ref that could read as an option is refused; one git can't resolve is not found.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task An_option_shaped_ref_is_refused_and_an_unknown_one_is_not_found()
    {
        using var arranged = Arrange(_before, _after);

        var option = await arranged.Diff.Changes(arranged.Path, "--output=/tmp/x", headRef: null, Token);
        var unknown = await arranged.Diff.Changes(arranged.Path, "no-such-branch", headRef: null, Token);

        Expect.That(option.IsError && option.Error.Code == "SND-CODEIDX-012", "an option-shaped ref is SND-CODEIDX-012");
        Expect.That(unknown.IsError && unknown.Error.Code == "SND-CODEIDX-002", "an unknown ref is SND-CODEIDX-002");
    }

    /// <summary>A main checkout is its own main checkout.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_checkout_is_its_own_main_checkout()
    {
        using var arranged = Arrange(_before, _after);

        var main = Ok(await arranged.Diff.MainCheckout(arranged.Path, Token));

        // By folder name: a temp folder may sit behind a symlink (macOS /var), which git resolves and the arrangement does not.
        Expect.That(string.Equals(Path.GetFileName(Path.TrimEndingDirectorySeparator(main)), Path.GetFileName(Path.TrimEndingDirectorySeparator(arranged.Path)), StringComparison.Ordinal), "the checkout's own folder");
    }

    private static T Ok<T>(Kernel.Result<T> result)
    {
        Expect.That(result.IsSuccess, result.IsError ? result.Error.Code + " " + result.Error.Message : "ok");
        return result.Value;
    }

    /// <summary>The commits a fake arrangement uses.</summary>
    /// <param name="digit">The hex digit the id repeats.</param>
    /// <returns>The commit.</returns>
    protected static CommitSha Commit(char digit) => CommitSha.From(new string(digit, 40));
}
