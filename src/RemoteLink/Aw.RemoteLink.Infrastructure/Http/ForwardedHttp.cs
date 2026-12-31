using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Infrastructure.Http;

/// <summary>
/// The three calls through the forward. It goes only to 127.0.0.1: no proxy, no redirect and no cookie, so a secret can't go on to an address an answer names.
/// </summary>
/// <param name="service">The name the other end gives itself in its ready answer.</param>
/// <param name="readyPath">The path that says what answers.</param>
/// <param name="pairPath">The path a pair code goes to.</param>
/// <param name="pingPath">The path that checks a credential.</param>
/// <param name="clock">The clock of the call's time limit.</param>
internal sealed class ForwardedHttp(string service, string readyPath, string pairPath, string pingPath, TimeProvider clock) : ILinkHttp, IDisposable
{
    private const string MarkerHeader = "X-Sindri-Remote";
    private const string TokenHeader = "X-Sindri-Token";
    private const string DataUnreadable = "SND-REMOTE-009";
    private const int BodyLimit = 64 * 1024;
    private const int FirstServerError = 500;
    private static readonly TimeSpan _within = TimeSpan.FromSeconds(10);
    private static readonly JsonSerializerOptions _json = AwJson.CreateOptions(ForwardedJsonContext.Default);
    private readonly HttpClient _http = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false, UseCookies = false }) { Timeout = Timeout.InfiniteTimeSpan };

    /// <inheritdoc />
    // A server error says nothing about who answers, so it reads as no answer: calling it another program would end the link for good.
    public async ValueTask<ReachedAnswer> Reached(int localPort, CancellationToken cancellationToken)
    {
        using var ask = Ask(HttpMethod.Get, localPort, readyPath);
        var answer = await Send(ask, cancellationToken).ConfigureAwait(false);
        if (answer is null || (int)answer.Status >= FirstServerError)
        {
            return ReachedAnswer.NoAnswer;
        }

        return Read<ReadyWire>(answer) is { } ready
            && string.Equals(ready.Service, service, StringComparison.Ordinal)
            && InstallId.Create(ready.InstallId) is { IsSuccess: true } install
            ? new ReachedAnswer(ReachKind.Sindri, install.Value)
            : ReachedAnswer.NotSindri;
    }

    /// <inheritdoc />
    public async ValueTask<Result<PairedDevice>> Pair(int localPort, PairCode code, string deviceName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(code);
        using var ask = Ask(HttpMethod.Post, localPort, pairPath);
        ask.Headers.Add(MarkerHeader, "1");
        ask.Content = new ByteArrayContent(AwJson.Serialize(new PairAsk(code.Value, deviceName), _json));
        ask.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        var answer = await Send(ask, cancellationToken).ConfigureAwait(false);
        if (answer is null)
        {
            return RemoteLinkErrors.PairRefused.With("nothing answered the pair call");
        }

        if (answer.Status != HttpStatusCode.OK)
        {
            return RemoteLinkErrors.PairRefused.With(string.Create(CultureInfo.InvariantCulture, $"the computer answered the pair call with {(int)answer.Status}"));
        }

        return Read<PairedWire>(answer) is { DeviceId: { Length: > 0 } device, Token: { Length: > 0 } token }
            ? new PairedDevice(new DeviceId(device), new DeviceCredential(token))
            : RemoteLinkErrors.AnswerUnreadable.With("the pair answer has no device or no credential");
    }

    /// <inheritdoc />
    public async ValueTask<CheckAnswer> Check(int localPort, DeviceCredential credential, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(credential);
        using var ask = Ask(HttpMethod.Get, localPort, pingPath);
        if (!ask.Headers.TryAddWithoutValidation(TokenHeader, credential.Value))
        {
            return new CheckAnswer(CheckKind.Other);
        }

        return await Send(ask, cancellationToken).ConfigureAwait(false) switch
        {
            null => new CheckAnswer(CheckKind.NoAnswer),
            { Status: HttpStatusCode.Unauthorized } => new CheckAnswer(CheckKind.Lost),
            var answer when Read<PingWire>(answer) is { Pid: > 0 } ping => new CheckAnswer(CheckKind.Ok, ping.Pid, ping.Epoch),
            { Status: HttpStatusCode.ServiceUnavailable } failed when Title(failed) == DataUnreadable => new CheckAnswer(CheckKind.DataUnreadable),
            _ => new CheckAnswer(CheckKind.Other),
        };
    }

    /// <inheritdoc />
    public void Dispose() => _http.Dispose();

    private static HttpRequestMessage Ask(HttpMethod method, int localPort, string path) =>
        new(method, new UriBuilder(Uri.UriSchemeHttp, "127.0.0.1", localPort, path).Uri);

    private static string? Title(HttpAnswer answer) =>
        AwJson.Deserialize<ForwardedProblemWire>(answer.Body, _json) is { IsSuccess: true } read ? read.Value.Title : null;

    private static T? Read<T>(HttpAnswer answer)
        where T : class =>
        answer.Status == HttpStatusCode.OK && AwJson.Deserialize<T>(answer.Body, _json) is { IsSuccess: true } read ? read.Value : null;

    private async ValueTask<HttpAnswer?> Send(HttpRequestMessage ask, CancellationToken cancellationToken)
    {
        using var late = new CancellationTokenSource(_within, clock);
        using var ends = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, late.Token);
        try
        {
            using var answer = await _http.SendAsync(ask, HttpCompletionOption.ResponseHeadersRead, ends.Token).ConfigureAwait(false);
            return new HttpAnswer(answer.StatusCode, await Body(answer, ends.Token).ConfigureAwait(false));
        }
#pragma warning disable CA1031 // Any failure of the call is "no answer"; only the caller's own cancellation is thrown on.
        catch (Exception)
#pragma warning restore CA1031
        {
            cancellationToken.ThrowIfCancellationRequested();
            return null;
        }
    }

    private static async ValueTask<byte[]> Body(HttpResponseMessage answer, CancellationToken cancellationToken)
    {
        var body = new byte[BodyLimit + 1];
        var stream = await answer.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            var read = await stream.ReadAtLeastAsync(body, body.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
            return read > BodyLimit ? [] : body[..read];
        }
    }
}
