using System.Globalization;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.iOS.Host.Fixtures;

/// <summary>The states a person meets when something goes wrong on a card, link or lock setting.</summary>
internal static partial class PhoneFixtures
{
    private static Dictionary<string, Func<object>> States() => new(StringComparer.Ordinal)
    {
        ["2e-use-a-key-copy-refused"] = CopyRefused,
        ["6c-boards-nineteen"] = static () => Home(LinkState.Connected(7415), sample: new Sample { BoardCount = 19 }),
        ["6c-boards-picker"] = static () =>
        {
            var home = Home(LinkState.Connected(7415), sample: new Sample { BoardCount = 19 });
            var boards = (BoardsViewModel)home.Pages[0].Model;
            boards.OpenBoards.Execute(parameter: null);
            ((BoardPickerSheet?)boards.Sheet)?.Groups[^1].Rows[2].Star.Execute(parameter: null);
            return home;
        },
        ["6q-boards-card-gone"] = CardGone,
        ["6r-card-link-failed"] = LinkFailed,
        ["6n-boards-kept"] = static () => Kept("Boards"),
        ["7n-needs-you-kept"] = static () => Kept("Needs You"),
        ["10n-usage-kept"] = static () => Kept("Usage"),
        ["L3b-lock-settings-refused"] = LockRefused,
    };

    private static HomeViewModel StillAway(LinkFailure why)
    {
        var home = Home(LinkState.Failed(why));
        // why: a next try long past reads "Trying now", so the picture shows that line and doesn't change with the clock
        home.Follow(LinkState.Reconnecting(6, detail: null, why) with { NextTry = DateTimeOffset.UnixEpoch });
        return home;
    }

    private static KeyLineViewModel CopyRefused()
    {
        var page = new KeyLineViewModel(_studio, "ecdsa-sha2-nistp256 AAAAE2VjZHNhLXNoYTItbmlzdHAyNTY= sindri-phone:studio", new RefusingClipboard(), Wait, Skip);
        page.Copy.Execute(parameter: null);
        return page;
    }

    // the card a person has open is not on the board at the next read
    private static HomeViewModel CardGone()
    {
        var sample = new Sample();
        var home = Home(LinkState.Connected(7415), sample: sample);
        var boards = (BoardsViewModel)home.Pages[0].Model;
        boards.Panes.Pick("card_1");
        sample.CardLeft = true;
        boards.Reload.Execute(parameter: null);
        return home;
    }

    // a tap on a link that the phone couldn't open
    private static HomeViewModel LinkFailed()
    {
        var home = Opened(PhoneCardFixtures.Terminal);
        if (((BoardsViewModel)home.Pages[0].Model).Panes.Beside is [PhoneBoardCard card])
        {
            _ = card.Link.Open(new Uri("https://github.com/acme/shop/pull/88"), static (_, _) => Task.FromResult(false));
        }

        return home;
    }

    private static LockSettingsViewModel LockRefused()
    {
        var page = new LockSettingsViewModel(on: true, TimeSpan.FromMinutes(5), static (_, _) => Task.FromResult<string?>(PhoneLabels.LockUnchanged), Skip);
        page.Toggle.Execute(parameter: null);
        return page;
    }

    private sealed partial record Sample
    {
        // set once the card is open, so that the next read no longer has it
        public bool CardLeft { get; set; }

        // how many boards the computer has; the first is the one with the cards
        public int BoardCount { get; init; }
    }

    private sealed class RefusingClipboard : IClipboard
    {
        public Task<bool> SetText(string text, CancellationToken cancellationToken) => Task.FromResult(false);
    }

    private sealed partial class Canned
    {
        // a card that has left is no longer on the board
        private string Now(string path) =>
            sample.Busy is { } busy && BusyBoard.Answer(path, busy) is { } said ? said
            : sample.CardLeft && string.Equals(path, "/sindri/boards/brd_1", StringComparison.Ordinal)
            ? Answer(path).Replace("\"id\":\"card_1\"", "\"id\":\"card_9\"", StringComparison.Ordinal)
            : sample.BoardCount > 0 && path.StartsWith("/sindri/boards", StringComparison.Ordinal)
                ? Many(path, sample.BoardCount) ?? Answer(path)
            : Answer(path);

        // The list, or one of the boards with the list, as Sindri sends it. The first board is a day's work; some others have a card that asks.
        private static string? Many(string path, int count)
        {
            var rows = string.Join(',', Enumerable.Range(2, count - 1).Select(Later).Prepend(Row));
            var id = path["/sindri/boards".Length..].TrimStart('/');
            var at = id.StartsWith("brd_", StringComparison.Ordinal) && int.TryParse(id.AsSpan(4), CultureInfo.InvariantCulture, out var n) ? n : 0;
            var (row, cards) = at == 1 ? (Row, Day) : (Later(at), at % 5 == 0 ? Asks : string.Empty);
            return id.Length == 0 ? $$"""{"boards":[{{rows}}]}"""
                : at == 0 ? null
                : $$$"""{"boards":[{{{rows}}}],"board":{"board":{{{row}}},"cards":[{{{cards}}}],"prOnly":[],"leftBehind":1}}""";
        }

        private static string Later(int n) =>
            string.Create(CultureInfo.InvariantCulture, $$"""{"id":"brd_{{n}}","name":"Release {{n}}","columns":["To Do"],"autoMove":false}""");

        private const string Asks = """{"card":{"id":"card_asks","column":"To Do","title":"Pick the release day","version":1},"status":{"word":"Needs you","tone":"waiting","line":"Asks","needsYou":true}}""";

        private static string Day => string.Join(',',
        [
            Card("card_1", "Retry the order export", "AW-412", "acme/shop#88", "pass"),
            Card("card_2", "Dark mode for the settings page", "AW-398", "acme/shop#85", "fail"),
            Card("card_3", "Sort the receipts by date", "AW-377", "acme/shop#71", "running"),
            """{"card":{"id":"card_4","column":"In Progress","title":"Fewer queries on the basket page","issueKey":"AW-371","version":1},"status":{"word":"Running","tone":"active","line":"Writes the query"},"sessions":["codex/s2"],"hadAgent":true}""",
            Card("card_5", "New icons for the order states", "AW-365", "acme/shop#60", "pass"),
            Card("card_6", "Faster sign in", "AW-350", "acme/shop#55", "fail"),
        ]);
    }

    private sealed class NoClipboard : IClipboard
    {
        public Task<bool> SetText(string text, CancellationToken cancellationToken) => Task.FromResult(true);
    }
}
