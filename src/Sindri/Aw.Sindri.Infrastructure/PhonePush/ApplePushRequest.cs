using System.Buffers;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Aw.Sindri.Core.PhonePush;

namespace Aw.Sindri.Infrastructure.PhonePush;

/// <summary>One request to Apple: HTTP/2, the headers Apple asks for, and the category-specific payload.</summary>
internal static class ApplePushRequest
{
    private static readonly TimeSpan _keep = TimeSpan.FromHours(1);

    internal static HttpRequestMessage Build(Uri url, PushNote note, string topic, string signed, DateTimeOffset now)
    {
        var silent = note.Category == PushCategory.WidgetRefresh;
        var category = note.Category switch
        {
            PushCategory.NeedsYou => "SINDRI_NEEDS_YOU",
            PushCategory.NeedsYouHighRisk => "SINDRI_NEEDS_YOU_HIGH_RISK",
            PushCategory.PrReady => "SINDRI_PR_READY",
            PushCategory.MateUpdate => "SINDRI_MATE_UPDATE",
            PushCategory.WidgetRefresh => "SINDRI_WIDGET_REFRESH",
            _ => throw new ArgumentOutOfRangeException(nameof(note)),
        };
        var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
            Content = new ByteArrayContent(Body(note, silent, category)),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        request.Headers.Authorization = new AuthenticationHeaderValue("bearer", signed);
        request.Headers.Add("apns-topic", topic);
        request.Headers.Add("apns-push-type", silent ? "background" : "alert");
        request.Headers.Add("apns-priority", silent ? "5" : "10");
        request.Headers.Add("apns-expiration", (now + _keep).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture));
        // Apple allows 64 bytes. A refresh must never replace an alert, or an ordinary question replace a high-risk one.
        var group = Encoding.UTF8.GetBytes(category + ":" + note.Tap);
        request.Headers.Add("apns-collapse-id", Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(group)));
        return request;
    }

    private static byte[] Body(PushNote note, bool silent, string category)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteStartObject("aps");
            if (silent)
            {
                json.WriteNumber("content-available", 1);
            }
            else
            {
                json.WriteString("category", category);
                json.WriteString("thread-id", note.Tap);
                json.WriteStartObject("alert");
                json.WriteString("title", Limit(note.Title ?? "Sindri"));
                var count = note.Waiting == 1 ? "1 question waits" : string.Create(CultureInfo.InvariantCulture, $"{note.Waiting} questions wait");
                json.WriteString("body", Limit(note.Summary ?? count));
                json.WriteEndObject();
                json.WriteString("sound", "default");
            }

            json.WriteEndObject();
            json.WriteString("open", note.Tap);
            if (!silent)
            {
                Routing(json, category, note);
            }

            json.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }

    private static void Routing(Utf8JsonWriter json, string category, PushNote note)
    {
        json.WriteString("category", category);
        if (note.Target is { } target)
        {
            json.WriteString("target", target);
        }

        if (note.Repo is { } repo)
        {
            json.WriteString("repo", repo);
        }

        if (note.PullNumber is { } number)
        {
            json.WriteNumber("pr", number);
        }
    }

    // Bound the encoded size even for escaped control characters. Never split a UTF-8 sequence.
    private static string Limit(string text)
    {
        var bytes = 0;
        var length = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            bytes += rune.Utf8SequenceLength;
            if (bytes > 256)
            {
                break;
            }

            length += rune.Utf16SequenceLength;
        }

        return text[..length];
    }
}
