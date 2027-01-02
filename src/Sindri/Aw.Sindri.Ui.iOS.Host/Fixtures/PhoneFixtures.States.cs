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
            : sample.BoardCount > 0 && string.Equals(path, "/sindri/boards", StringComparison.Ordinal) ? Many(sample.BoardCount) : Answer(path);

        private static string Many(int count) =>
            $$"""{"boards":[{{Row}},{{string.Join(',', Enumerable.Range(2, count - 1).Select(static n => string.Create(CultureInfo.InvariantCulture, $$"""{"id":"brd_{{n}}","name":"Release {{n}}","columns":["To Do"],"autoMove":false}""")))}}]}""";
    }

    private sealed class NoClipboard : IClipboard
    {
        public Task<bool> SetText(string text, CancellationToken cancellationToken) => Task.FromResult(true);
    }
}
