using System.Net;
using System.Text;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.iOS.Host.Fixtures;

/// <summary>The states a person meets when something goes wrong or takes long, and pages with long names and many items.</summary>
internal static partial class PhoneFixtures
{
    private static Dictionary<string, Func<object>> States() => new(StringComparer.Ordinal)
    {
        ["1d-computers-set-aside"] = SetAside,
        ["2e-use-a-key-copy-refused"] = CopyRefused,
        ["6q-boards-card-gone"] = CardGone,
        ["6r-card-link-failed"] = LinkFailed,
        ["L3b-lock-settings-refused"] = LockRefused,
        ["L4c-notifications-failed"] = NoticesFailed,
        ["L4d-notifications-empty"] = NoticesEmpty,
        ["2d-add-computer-refused"] = NoPassword,
        ["7g-needs-you-long"] = () => Home(LinkState.Connected(7415), "Needs You", sample: new Sample(Many: true)),
        ["8k-live-wall-unread"] = () => ReadAgain(Home(LinkState.Connected(7415), "Wall", sample: new Sample(WallUnread: true))),
        ["8l-live-wall-starting"] = () => Started(Home(LinkState.Connected(7415), "Wall"), "sindri-new"),
        ["8m-live-wall-new-agent-ready"] = () => Started(Home(LinkState.Connected(7415), "Wall"), "web", typing: true),
        ["8n-live-wall-start-missing"] = () => Started(Home(LinkState.Connected(7415), "Wall"), "sindri-new", patience: TimeSpan.Zero),
        ["10d-usage-failed"] = () => Home(LinkState.Connected(7415), "Usage", sample: new Sample(Broken: "/sindri/home")),
        ["6f-boards-unread"] = () => Home(LinkState.Connected(7415), sample: new Sample(Broken: "/sindri/boards")),
        ["6g-boards-loading"] = () => Home(LinkState.Connected(7415), sample: new Sample(Slow: true)),
    };

    // saved computers with long names, under the line about a file that couldn't be read
    private static ComputersViewModel SetAside()
    {
        var list = new ComputersViewModel(Skip, Skip, Skip, Skip, Wait);
        list.Show(
            [
                new ComputerRow("the build machine under the desk in the back office", "deploy-and-release@build-machine-back-office.example.internal · last connected 3 weeks ago", PhoneTone.Neutral, Nothing()),
                new ComputerRow("studio-mac", "dev@studio-mac.local · connected", PhoneTone.Ok, Nothing()),
                new ComputerRow("devbox", "dev@192.168.1.20 · couldn't connect", PhoneTone.Error, Nothing()),
                new ComputerRow("work laptop", "dev@work-mbp.local · asleep or off", PhoneTone.Warning, Nothing()),
            ],
            "After 5 minutes",
            "computers-2026-01-02.unread.json");
        return list;
    }

    // a tap on the main button before the password was typed
    private static ComputerFormViewModel NoPassword()
    {
        var form = Form(FormMode.Add, "studio-mac.local");
        form.Submit.Execute(parameter: null);
        return form;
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

    private static NoticesViewModel NoticesFailed()
    {
        var page = new NoticesViewModel(Wait, Skip, Skip);
        page.Show(
            refused: false,
            [
                new(ComputerId.Create("studio-mac").Value, "studio-mac", "Apple gave this phone no address for notifications.", isOn: true, Nothing()) { IsFault = true },
                new(ComputerId.Create("devbox").Value, "devbox", "It didn't get the address. Tried again at the next connect.", isOn: true, Nothing()) { IsFault = true },
            ],
            canTryAgain: true);
        return page;
    }

    private static NoticesViewModel NoticesEmpty()
    {
        var page = new NoticesViewModel(Wait, Skip, Skip);
        page.Show(refused: false, []);
        return page;
    }

    // the wall says why only while it shows, so it reads once more now that it does
    private static HomeViewModel ReadAgain(HomeViewModel home)
    {
        foreach (var wall in home.Pages.Select(static p => p.Model).OfType<PhoneWallViewModel>())
        {
            wall.Reload.Execute(parameter: null);
        }

        return home;
    }

    // the wall after a start, as it stands until a read has the new agent
    private static HomeViewModel Started(HomeViewModel home, string session, bool typing = false, TimeSpan? patience = null)
    {
        var wall = home.Pages.Select(static p => p.Model).OfType<PhoneWallViewModel>().Single();
        wall.IsTypingThere = typing;
        wall.Patience = patience ?? TimeSpan.FromSeconds(30);
        wall.Follow(session);
        if (typing || patience is not null)
        {
            wall.Reload.Execute(parameter: null);
        }

        return home;
    }

    private sealed partial record Sample
    {
        // set once the card is open, so that the next read no longer has it
        public bool CardLeft { get; set; }
    }

    private sealed class RefusingClipboard : IClipboard
    {
        public Task<bool> SetText(string text, CancellationToken cancellationToken) => Task.FromResult(false);
    }

    private sealed partial class Canned
    {
        private const string Down = """{"type":"about:blank","title":"SND-CLI-001","status":503,"detail":"Sindri is still starting on the computer and can't answer yet (fix: try again in a moment)"}""";

        // the state of a page that the answers make
        public Sample Case { get; init; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri?.AbsolutePath ?? string.Empty;
            if (Case.Slow && string.Equals(path, "/sindri/boards", StringComparison.Ordinal))
            {
                // why: an answer that never comes keeps the page on its "Loading" line
                return new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously).Task;
            }

            if (Refused(path) is { } refused)
            {
                return Say(refused.Status, refused.Body);
            }

            if (Case.Many && string.Equals(path, "/sindri/needs-you", StringComparison.Ordinal))
            {
                return Say(HttpStatusCode.OK, PhoneQuestionFixtures.Many(AsOf));
            }

            return Say(path.EndsWith("/reply", StringComparison.Ordinal) ? HttpStatusCode.BadRequest : HttpStatusCode.OK, Now(path));
        }

        private (HttpStatusCode Status, string Body)? Refused(string path) =>
            string.Equals(path, Case.Broken, StringComparison.Ordinal) ? (HttpStatusCode.ServiceUnavailable, Down)
            : Case.Unread && string.Equals(path, "/sindri/needs-you", StringComparison.Ordinal) ? (HttpStatusCode.BadRequest, Unread)
            : null;

        // a card that has left is no longer on the board
        private string Now(string path) => Case.CardLeft && string.Equals(path, "/sindri/boards/brd_1", StringComparison.Ordinal)
            ? Answer(path).Replace("\"id\":\"card_1\"", "\"id\":\"card_9\"", StringComparison.Ordinal)
            : Answer(path);

        private static Task<HttpResponseMessage> Say(HttpStatusCode status, string body) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
    }
}
