using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Linear;

namespace Aw.Sindri.Ui.Tests.Linear;

/// <summary>Issue 3094: an issue the open since-you-looked card shows is not listed again under it, and J and K walk the card's rows before the list's.</summary>
[Lane(TestLane.Unit)]
public sealed class LinearWorkOnceTests
{
    private readonly LinearFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string[] Listed(LinearWorkViewModel work) => [.. work.Mine.ShownRows.Concat(work.Teams.ShownRows).Select(r => r.Key)];

    // the fixture's five issues, whatever the page draws of them
    private static string[] Whole(LinearWorkViewModel work) => [.. work.Mine.Rows.Concat(work.Teams.Rows).Select(r => r.Key)];

    private static string[] UnderTheCard(LinearWorkViewModel work) => [.. Whole(work).Except(["ENG-12", "ENG-31"], StringComparer.Ordinal)];

    [Fact]
    public async Task An_issue_the_open_card_shows_is_not_listed_again()
    {
        var work = await _f.Shown(Token);

        Assert.Equal(3, Listed(work).Length);
        Assert.Equal(UnderTheCard(work), Listed(work), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_folded_card_leaves_the_whole_list_and_opening_it_takes_its_issues_out_again()
    {
        var work = await _f.Shown(Token);

        await work.ToggleStrip();
        var folded = Listed(work);
        await work.ToggleStrip();

        Assert.Equal(5, folded.Length);
        Assert.Equal(Whole(work), folded, StringComparer.Ordinal);
        Assert.Equal(UnderTheCard(work), Listed(work), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Mark_all_seen_brings_the_whole_list_back()
    {
        var work = await _f.Shown(Token);

        await work.MarkAllSeen();

        Assert.Equal(5, Listed(work).Length);
        Assert.Equal(Whole(work), Listed(work), StringComparer.Ordinal);
    }

    [Fact]
    public async Task J_walks_the_cards_rows_and_then_the_list()
    {
        var work = await _f.Shown(Token);
        var walked = new List<string?>();

        for (var i = 0; i < 3; i++)
        {
            work.Move(1);
            walked.Add(work.SelectedKey);
        }

        Assert.Equal(["ENG-31", "ENG-12", UnderTheCard(work)[0]], walked);
    }
}
