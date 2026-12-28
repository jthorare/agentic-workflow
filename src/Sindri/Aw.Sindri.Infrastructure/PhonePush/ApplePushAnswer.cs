using System.Globalization;
using System.Net;
using System.Text.Json;
using Aw.Sindri.Core.PhonePush;

namespace Aw.Sindri.Infrastructure.PhonePush;

/// <summary>What one request came to.</summary>
/// <param name="Outcome">What to tell the caller when nothing more is tried.</param>
/// <param name="Again">Whether a later try may get through.</param>
internal sealed record ApplePushAnswer(PushOutcome Outcome, bool Again)
{
    internal static async ValueTask<ApplePushAnswer> Read(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.StatusCode == HttpStatusCode.OK)
        {
            return new ApplePushAnswer(new PushOutcome(PushResult.Sent), Again: false);
        }

        var (reason, since) = Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
        var status = (int)response.StatusCode;
        var said = reason ?? string.Create(CultureInfo.InvariantCulture, $"status-{status}");
        return response.StatusCode == HttpStatusCode.Gone
            ? new ApplePushAnswer(new PushOutcome(PushResult.Gone, said, since), Again: false)
            : new ApplePushAnswer(new PushOutcome(PushResult.Failed, said), Again: status == 429 || status >= 500);
    }

    // why: the reason is shown by doctor, so only a plain word of Apple's is taken over
    private static (string? Reason, DateTimeOffset? Since) Parse(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return (null, null);
            }

            var reason = root.TryGetProperty("reason", out var word) && word.ValueKind == JsonValueKind.String
                && word.GetString() is { Length: > 0 and <= 64 } text && text.All(char.IsAsciiLetter)
                    ? text
                    : null;
            DateTimeOffset? since = root.TryGetProperty("timestamp", out var at) && at.ValueKind == JsonValueKind.Number && at.TryGetInt64(out var milliseconds)
                && milliseconds is > 0 and < 253_402_300_799_999
                    ? DateTimeOffset.FromUnixTimeMilliseconds(milliseconds)
                    : null;
            return (reason, since);
        }
        catch (JsonException)
        {
            return (null, null);
        }
    }
}
