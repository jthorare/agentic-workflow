using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Context;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Context;

namespace Aw.Sindri.Ui.Tests.Context;

/// <summary>
/// Issue 4713: an index at another commit, or a stale one, may predate the symbol or its call sites, so "no edges" proves nothing about the code at the map's commit.
/// The callers / callees panel says "none found" only for an answer at state ok and at the map's commit; otherwise it shows its caption and no claim.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class CallsPanelMismatchTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_index_at_another_commit_makes_no_none_found_claim(bool callers)
    {
        CallsPanelViewModel panel = new(callers, NoEdges("ok", asOfCommit: "1234567", asOfMismatch: true));

        Assert.True(panel.Empty is null, string.Create(CultureInfo.InvariantCulture, $"Caption \"{panel.Caption}\" with Empty \"{panel.Empty}\""));
        Assert.False(panel.HasEmpty);
        Assert.Equal("from 7c3e1a2, not 1234567", panel.Caption);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_stale_answer_makes_no_none_found_claim(bool callers)
    {
        CallsPanelViewModel panel = new(callers, NoEdges("stale", asOfCommit: null, asOfMismatch: false));

        Assert.True(panel.Empty is null, string.Create(CultureInfo.InvariantCulture, $"Caption \"{panel.Caption}\" with Empty \"{panel.Empty}\""));
        Assert.False(panel.HasEmpty);
        Assert.Equal("from 7c3e1a2, stale", panel.Caption);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_stale_answer_at_another_commit_makes_no_none_found_claim(bool callers)
    {
        CallsPanelViewModel panel = new(callers, NoEdges("stale", asOfCommit: "1234567", asOfMismatch: true));

        Assert.True(panel.Empty is null, string.Create(CultureInfo.InvariantCulture, $"Caption \"{panel.Caption}\" with Empty \"{panel.Empty}\""));
        Assert.False(panel.HasEmpty);
    }

    // Guard: an index at the map's commit read the code, so its "no edges" is a fact about it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_index_at_the_map_commit_with_no_edges_keeps_none_found(bool callers)
    {
        CallsPanelViewModel panel = new(callers, NoEdges("ok", asOfCommit: null, asOfMismatch: false));

        Assert.True(string.Equals(panel.Empty, Labels.ContextCallsNone, StringComparison.Ordinal), string.Create(CultureInfo.InvariantCulture, $"Caption \"{panel.Caption}\" with Empty \"{panel.Empty}\""));
        Assert.True(panel.HasEmpty);
    }

    // A symbols answer at the map's commit 7c3e1a2 with no edges; asOfCommit and asOfMismatch say whether the index is at another commit.
    private static SymbolsView NoEdges(string state, string? asOfCommit, bool asOfMismatch) =>
        new(state, Reason: null, [], Commit: "7c3e1a2", AsOfCommit: asOfCommit, AsOfMismatch: asOfMismatch);
}
