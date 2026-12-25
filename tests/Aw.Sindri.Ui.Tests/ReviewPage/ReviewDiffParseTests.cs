using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Tests.ReviewPage;

/// <summary>A file's patch is read into hunks only when its lines are first shown (#3802): a 500-file pull request lists every file at once and reads the ones that start open.</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewDiffParseTests
{
    private const int FileTotal = 500;

    private const int LinesPerFile = 20;

    private readonly ReviewPageFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<ReviewPageViewModel> OpenedBig()
    {
        _f.Server.ReviewPageAnswer = new RouteAnswer(HttpStatusCode.OK, ReviewPageFixture.BigDiff(FileTotal, LinesPerFile));
        return await _f.Opened(Token);
    }

    private static List<ReviewDiffFileViewModel> Files(ReviewPageViewModel page) => [.. page.Diff.Groups.SelectMany(static g => g.Files)];

    private static int Parsed(ReviewPageViewModel page) => Files(page).Count(static f => f.IsParsed);

    private static int Lines(ReviewPageViewModel page) => page.Diff.Rows.Count(static r => r.Kind == ReviewDiffRowKind.Line);

    [Fact]
    public async Task At_open_only_the_files_that_start_open_are_parsed()
    {
        var page = await OpenedBig();
        var open = Files(page).Count(static f => f.IsOpen);

        Assert.Equal((FileTotal, true, open), (Files(page).Count, open < FileTotal, Parsed(page)));
    }

    [Fact]
    public async Task Unfolding_a_file_parses_it_and_adds_its_lines()
    {
        var page = await OpenedBig();
        var lines = Lines(page);
        var last = Files(page)[^1];

        last.IsFolded = false;

        Assert.Equal((true, lines + LinesPerFile), (last.IsParsed, Lines(page)));
    }

    [Fact]
    public async Task A_file_opened_from_the_tree_has_its_lines()
    {
        var page = await OpenedBig();
        var lines = Lines(page);

        _ = page.Diff.RevealFile(ReviewPageFixture.FilePath(FileTotal - 1));

        Assert.Equal(lines + LinesPerFile, Lines(page));
    }

    [Fact]
    public async Task Focusing_a_line_parses_no_folded_file_before_it()
    {
        var page = await OpenedBig();
        var last = Files(page)[^1];
        last.IsFolded = false;
        var parsed = Parsed(page);

        page.Diff.FocusLine(last.Hunks[0].Lines[0]);

        Assert.Equal((last.Path, parsed), (page.Diff.FocusedFile?.Path, Parsed(page)));
    }
}
