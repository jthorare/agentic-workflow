using System.Net;
using System.Text;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.iOS.Host.Fixtures;

/// <summary>The states a person meets when a read fails or takes long, and pages with long names and many items.</summary>
internal static partial class PhoneFixtures
{
    private static Dictionary<string, Func<object>> States() => new(StringComparer.Ordinal)
    {
        ["1d-computers-set-aside"] = SetAside,
        ["2d-add-computer-refused"] = NoPassword,
        ["7g-needs-you-long"] = () => Home(LinkState.Connected(7415), "Needs You", sample: new Sample(Many: true)),
        ["8k-live-wall-unread"] = () => ReadAgain(Home(LinkState.Connected(7415), "Wall", sample: new Sample(WallUnread: true))),
        ["10d-usage-failed"] = () => Home(LinkState.Connected(7415), "Usage", sample: new Sample(Broken: "/sindri/home")),
        ["E3-boards-unread"] = () => Home(LinkState.Connected(7415), sample: new Sample(Broken: "/sindri/boards")),
        ["E4-boards-loading"] = () => Home(LinkState.Connected(7415), sample: new Sample(Slow: true)),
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

    // the wall says why only while it shows, so it reads once more now that it does
    private static HomeViewModel ReadAgain(HomeViewModel home)
    {
        foreach (var wall in home.Pages.Select(static p => p.Model).OfType<PhoneWallViewModel>())
        {
            wall.Reload.Execute(parameter: null);
        }

        return home;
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

            return Say(path.EndsWith("/reply", StringComparison.Ordinal) ? HttpStatusCode.BadRequest : HttpStatusCode.OK, Answer(path));
        }

        private (HttpStatusCode Status, string Body)? Refused(string path) =>
            string.Equals(path, Case.Broken, StringComparison.Ordinal) ? (HttpStatusCode.ServiceUnavailable, Down)
            : Case.Unread && string.Equals(path, "/sindri/needs-you", StringComparison.Ordinal) ? (HttpStatusCode.BadRequest, Unread)
            : null;

        private static Task<HttpResponseMessage> Say(HttpStatusCode status, string body) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
    }
}
