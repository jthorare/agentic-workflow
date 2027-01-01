using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Aw.Kernel.Json;
using Aw.RemoteLink.Core;

namespace Aw.Sindri.Ui.Phone.Http;

/// <summary>Gives a paired computer this phone's address for notifications, or takes it back. Nothing here logs or repeats the address.</summary>
internal static class PushCalls
{
    private static readonly TimeSpan _within = TimeSpan.FromSeconds(10);
    private static readonly JsonSerializerOptions _json = AwJson.CreateOptions(PushJsonContext.Default);

    /// <summary>Sends one call through the forward.</summary>
    /// <param name="sindri">The handler; it stays open.</param>
    /// <param name="forward">The forward's address.</param>
    /// <param name="credential">This phone's credential on that computer.</param>
    /// <param name="give">The address to store and the alerts that are wanted, or null to take the address back.</param>
    /// <param name="clock">The clock.</param>
    /// <returns>What came of it.</returns>
    internal static async Task<PushAnswer> Send(HttpMessageHandler sindri, Uri forward, DeviceCredential credential, PushAddressAsk? give, TimeProvider clock)
    {
        using var http = new HttpClient(sindri, disposeHandler: false);
        using var ask = new HttpRequestMessage(give is null ? HttpMethod.Delete : HttpMethod.Put, new Uri(forward, "/app/push"));
        if (!ask.Headers.TryAddWithoutValidation("X-Sindri-Token", credential.Value))
        {
            return PushAnswer.Failed;
        }

        if (give is not null)
        {
            ask.Content = new ByteArrayContent(AwJson.Serialize(give, _json));
            ask.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        }

        using var late = new CancellationTokenSource(_within, clock);
        try
        {
            using var answer = await http.SendAsync(ask, late.Token).ConfigureAwait(false);
            return Read(answer.StatusCode, await answer.Content.ReadAsByteArrayAsync(late.Token).ConfigureAwait(false));
        }
        catch (HttpRequestException)
        {
            return PushAnswer.Failed;
        }
        catch (OperationCanceledException)
        {
            return PushAnswer.Failed;
        }
    }

    // why the code of a 403: a Sindri without the route has no allow-list row for it either, and its gate refuses with this one before routing says 404 or 405.
#pragma warning disable IDE0072 // why: every other status is a failed call
    private static PushAnswer Read(HttpStatusCode status, byte[] body) => status switch
    {
        HttpStatusCode.OK when SaysNoKey(body) => PushAnswer.NoKey,
        HttpStatusCode.NoContent or HttpStatusCode.OK => PushAnswer.Done,
        HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed => PushAnswer.NoRoute,
        HttpStatusCode.Forbidden when IsClosedRoute(body) => PushAnswer.NoRoute,
        _ => PushAnswer.Failed,
    };
#pragma warning restore IDE0072

    // why only a plain no: a body that can't be read says nothing, and the address was stored
    private static bool SaysNoKey(byte[] body) => AwJson.Deserialize<PushStoredWire>(body, _json) is { IsSuccess: true, Value.CanSend: false };

    private static bool IsClosedRoute(byte[] body) =>
        AwJson.Deserialize<PushProblemWire>(body, _json) is { IsSuccess: true } read
            && string.Equals(read.Value.Title, "SND-AUTH-002", StringComparison.Ordinal);
}
