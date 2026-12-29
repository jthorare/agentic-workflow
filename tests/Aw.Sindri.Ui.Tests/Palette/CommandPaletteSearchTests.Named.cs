using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Board;
using Aw.Sindri.Ui.ViewModels.Palette;
using Aw.Sindri.Ui.ViewModels.Shell;

namespace Aw.Sindri.Ui.Tests.Palette;

/// <summary>The tests that the search card of issue 6088 names: what a person gets from a key, a pasted link and an empty box.</summary>
public sealed partial class CommandPaletteSearchTests
{
    [Fact]
    public Task Issue_key_finds_its_card_first() => UiThread.Run(async () =>
    {
        _server.Found["eng-12"] = _retry;   // a pull request and the tracker's issue answer the same words
        var shell = await Shell(BoardSamples.Card("crd_10", "In Progress", "Retry budget per tenant", issue: "ENG-12"));

        await Typed(shell, "ENG-12");
        await Until(() => Shown(shell).Contains("#12 Retry the upload", StringComparer.Ordinal));
        var first = shell.Palette.Entries[0];
        var (heading, chosen) = (shell.Palette.Sections[0].Heading, ReferenceEquals(first, shell.Palette.Selected));
        await shell.Palette.Run(shell.Palette.Selected, Token);

        Assert.Equal(("Cards", "ENG-12 Retry budget per tenant", true), (heading, first.Label, chosen));
        Assert.Equal((PageId.Work, "crd_10", false), (shell.CurrentPage, shell.Board.SelectedCard?.Id, shell.Palette.IsOpen));
    }, Token);

    [Theory]
    [InlineData("https://github.com/acme/app/issues/4469", "crd_9", "#4469 Rate limit the export")]
    [InlineData("https://linear.app/acme/issue/ENG-12/retry-budget", "crd_10", "ENG-12 Retry budget per tenant")]
    public Task Pasted_link_opens_the_card(string link, string card, string label) => UiThread.Run(async () =>
    {
        var shell = await Shell(BoardSamples.Card("crd_10", "In Progress", "Retry budget per tenant", issue: "ENG-12"));

        await Typed(shell, link);
        var chosen = shell.Palette.Selected?.Label;
        await shell.Palette.Run(shell.Palette.Selected, Token);

        Assert.Equal(label, chosen);
        Assert.Equal((PageId.Work, card, false), (shell.CurrentPage, shell.Board.SelectedCard?.Id, shell.Palette.IsOpen));
    }, Token);

    [Fact]
    public Task Nothing_typed_lists_agents_at_work() => UiThread.Run(async () =>
    {
        const string Asking = "codex/bbbbbbbb-0000-4000-8000-000000000002";
        const string Running = "claude-code/aaaaaaaa-0000-4000-8000-000000000001";
        var shell = await Shell();

        await Until(() => shell.Palette.Sections.Any(s => string.Equals(s.Heading, "Agents at work", StringComparison.Ordinal)));
        var agents = shell.Palette.Sections.Single(s => string.Equals(s.Heading, "Agents at work", StringComparison.Ordinal)).Entries;

        // the one that waits on the person first; the idle one is not at work
        Assert.Equal(["agent:" + Asking, "agent:" + Running], agents.Select(e => e.Id), StringComparer.Ordinal);
        Assert.Equal(["web · waiting on you", "api · working"], agents.Select(e => e.Detail), StringComparer.Ordinal);
        Assert.Equal([PaletteDot.Waiting, PaletteDot.Running], agents.Select(e => e.Dot));
        Assert.Empty(_server.SearchQueries);

        await shell.Palette.Run(agents[1], Token);

        Assert.Equal((PageId.Agents, Running, false), (shell.CurrentPage, shell.SheetSubject, shell.Palette.IsOpen));
    }, Token);
}
