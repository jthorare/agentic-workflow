using System.Buffers;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Aw.Sindri.Core.PhonePush;

namespace Aw.Sindri.Infrastructure.PhonePush;

/// <summary>One request to Apple: HTTP/2, the headers Apple asks for, and a body that holds a count and the word a tap brings back.</summary>
internal static class ApplePushRequest
{
    private static readonly TimeSpan _keep = TimeSpan.FromHours(1);

    internal static HttpRequestMessage Build(Uri url, PushNote note, string topic, string signed, DateTimeOffset now)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
            Content = new ByteArrayContent(Body(note)),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        request.Headers.Authorization = new AuthenticationHeaderValue("bearer", signed);
        request.Headers.Add("apns-topic", topic);
        request.Headers.Add("apns-push-type", "alert");
        request.Headers.Add("apns-priority", "10");
        request.Headers.Add("apns-expiration", (now + _keep).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture));
        // why: a newer count replaces the older one on the phone; each computer keeps its own (Apple allows 64 bytes)
        request.Headers.Add("apns-collapse-id", "needs-you:" + note.Tap);
        return request;
    }

    private static byte[] Body(PushNote note)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteStartObject("aps");
            json.WriteStartObject("alert");
            json.WriteString("body", note.Waiting == 1 ? "1 question waits" : string.Create(CultureInfo.InvariantCulture, $"{note.Waiting} questions wait"));
            json.WriteEndObject();
            json.WriteString("sound", "default");
            json.WriteEndObject();
            json.WriteString("open", note.Tap);
            json.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }
}
