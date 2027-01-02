using Aw.RemoteLink.Core;
using Aw.Sindri.Contracts;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Phone.Snapshots;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.iOS.Host.Fixtures;

/// <content>The tabs as the app opens: what the phone kept, while it connects.</content>
internal static partial class PhoneFixtures
{
    private static HomeViewModel Kept(string tab)
    {
        // why: a year that is over, so the line's words don't change with the day of the picture
        var at = new DateTimeOffset(2025, 3, 4, 9, 41, 0, TimeSpan.Zero);
        var board = new BoardRowView("brd_1", "Sprint", ["Todo", "In Progress", "Done"]);
        var row = new KeptRow("decision:DEC-1", "Push the export fix", "asked by a session", "Push the branch and open a pull request?");
        var codex = new UsageProviderView("codex", "ok", at, [new UsageWindowView("weekly", 42, ResetsAt: null)]);
        var folder = Directory.CreateTempSubdirectory("aw-phone-kept-").FullName;
        var cache = new SnapshotCache(new PlainFiles(folder));
        Task.WaitAll(
            cache.Keep("studio", BoardsSnapshot.Of(at, [board], new ComposedBoardView(
                board,
                [
                    new BoardCardView(new BoardCardRowView("card_1", "In Progress", "Retry the order export when the bucket is slow", "SHOP-41")),
                    new BoardCardView(new BoardCardRowView("card_2", "In Progress", "Show the delivery day in the order mail", "SHOP-44")),
                ],
                [],
                LeftBehind: 0)), cache.Turn),
            cache.Keep("studio", new NeedsYouSnapshot(at, [row]), cache.Turn),
            cache.Keep("studio", new UsageSnapshot(at, new UsageLimitsView([codex])), cache.Turn));
        var home = Home(LinkState.Reaching, tab, new Sample { Kept = new ComputerSnapshots(cache, "studio") });
        Directory.Delete(folder, recursive: true);   // the tabs have read it
        return home;
    }

    private sealed partial record Sample
    {
        /// <summary>Gets what the tabs draw in place of reading anything.</summary>
        public ComputerSnapshots? Kept { get; init; }
    }
}
