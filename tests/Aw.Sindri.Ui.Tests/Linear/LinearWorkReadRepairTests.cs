using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Linear;

/// <summary>What a failed read must not leave beside it (#5259): a count of zero nobody read, an all-clear, or a "Show more" that would mix two filters' rows.</summary>
[Lane(TestLane.Unit)]
public sealed class LinearWorkReadRepairTests
{
    private readonly LinearFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static RouteAnswer Busy() => RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-LEDGER-002", "the ledger is busy");

    private void ListAnswers(RouteAnswer answer) => (_f.Mine, _f.Teams) = (answer, answer);

    [Fact]
    public async Task A_failed_first_changes_read_gives_the_card_no_count()
    {
        _f.Server.LinearSinceAnswer = Busy();

        var work = await _f.Shown(Token);

        Assert.Equal((true, "Since you last looked"), (work.StripFailed, work.StripName));
    }

    [Fact]
    public async Task A_bare_404_after_a_good_empty_read_takes_the_none_assigned_line_away()
    {
        _f.Mine = LinearFixture.Nothing("mine");
        _f.Teams = LinearFixture.Nothing("teams");
        var work = await _f.Shown(Token);
        ListAnswers(new RouteAnswer(HttpStatusCode.NotFound, string.Empty));

        await work.Refresh(LinearFixture.Url, Token);

        Assert.Equal((true, "Couldn't load your issues", string.Empty), (work.IsSindriOlder, work.Mine.Empty, work.Mine.Count));
    }

    [Fact]
    public async Task After_a_failed_filter_read_there_is_no_Show_more_of_the_new_filter_over_the_old_rows()
    {
        var first = LinearFixture.Golden("mine");
        (first["next"], first["total"]) = ("cursor-1", 60);
        _f.Mine = LinearFixture.Served(first);
        var work = await _f.Shown(Token);
        var (rows, count) = (work.Mine.Rows.Count, work.Mine.Count);
        var mine = _f.Mine;
        ListAnswers(Busy());
        work.Filter("team").Pick("ENG");
        await work.Reading;
        ListAnswers(mine);

        await work.ShowMore();

        Assert.Equal((false, rows, count), (work.HasMore, work.Mine.Rows.Count, work.Mine.Count));
    }
}
