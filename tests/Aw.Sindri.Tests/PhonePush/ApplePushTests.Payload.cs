using System.Globalization;
using System.Text.Json;
using Aw.Sindri.Core.PhonePush;

namespace Aw.Sindri.Tests.PhonePush;

public sealed partial class ApplePushTests
{
    [Fact]
    public async Task A_note_goes_to_Apple_over_HTTP_2_with_the_headers_Apple_asks_for()
    {
        var outcome = await Send(Sender());

        Assert.Equal(PushResult.Sent, outcome.Result);
        var request = Assert.Single(_apple.Requests);
        Assert.Equal(("HTTP/2", "POST", "/3/device/" + _address), (request.Protocol, request.Method, request.Path));
        Assert.Equal("com.example.sindri", request.Headers["apns-topic"]);
        Assert.Equal("alert", request.Headers["apns-push-type"]);
        Assert.Equal("10", request.Headers["apns-priority"]);
        Assert.Equal(64, request.Headers["apns-collapse-id"].Length);
        Assert.Equal((_clock.GetUtcNow() + TimeSpan.FromHours(1)).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture), request.Headers["apns-expiration"]);
    }

    [Fact]
    public async Task Background_refresh_has_only_content_available_and_the_opaque_install_key()
    {
        var note = new PushNote(0, "tap-1", PushCategory.WidgetRefresh, "ignored", "ignored", "ignored", "ignored", 5);
        _ = await Sender().Send(Phone, note, Cancel);
        var request = Assert.Single(_apple.Requests);
        Assert.Equal("background", request.Headers["apns-push-type"]);
        Assert.Equal("5", request.Headers["apns-priority"]);
        Assert.Equal("""{"aps":{"content-available":1},"open":"tap-1"}""", request.Body);
    }

    [Fact]
    public async Task A_busy_server_does_not_trigger_an_extra_silent_attempt()
    {
        _apple.Next.Enqueue((503, null));

        var result = await Sender().Send(Phone, new PushNote(0, "tap-1", PushCategory.WidgetRefresh), Cancel);

        Assert.Equal(PushResult.Failed, result.Result);
        _ = Assert.Single(_apple.Requests);
    }

    [Fact]
    public async Task Alert_categories_collapse_separately_and_preserve_the_target_and_bounded_text()
    {
        var sender = Sender();
        var names = new[] { "SINDRI_NEEDS_YOU", "SINDRI_NEEDS_YOU_HIGH_RISK", "SINDRI_PR_READY", "SINDRI_MATE_UPDATE" };
        foreach (var category in Enum.GetValues<PushCategory>().Where(static c => c != PushCategory.WidgetRefresh))
        {
            var note = new PushNote(1, "tap-1", category, "Checkout", new string('é', 150), "target-1", "owner/repo", 7);
            _ = await sender.Send(Phone, note, Cancel);
        }

        var requests = _apple.Requests.ToArray();
        Assert.Equal(4, requests.Select(static r => r.Headers["apns-collapse-id"]).Distinct(StringComparer.Ordinal).Count());
        for (var i = 0; i < requests.Length; i++)
        {
            using var doc = JsonDocument.Parse(requests[i].Body);
            var root = doc.RootElement;
            var aps = root.GetProperty("aps");
            Assert.Equal(names[i], aps.GetProperty("category").GetString());
            Assert.Equal(names[i], root.GetProperty("category").GetString());
            Assert.Equal("tap-1", aps.GetProperty("thread-id").GetString());
            Assert.Equal("Checkout", aps.GetProperty("alert").GetProperty("title").GetString());
            Assert.Equal(new string('é', 128), aps.GetProperty("alert").GetProperty("body").GetString());
            Assert.Equal("target-1", root.GetProperty("target").GetString());
            Assert.Equal("owner/repo", root.GetProperty("repo").GetString());
            Assert.Equal(7, root.GetProperty("pr").GetInt32());
        }
    }
}
