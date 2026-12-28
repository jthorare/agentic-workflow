using Aw.Kernel.Json;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.Api;

/// <summary>The real stopper: each call goes out once with the human token, never retried.</summary>
internal sealed class HttpSessionStopper(HttpClient http, IHumanTokenSource token) : ISessionStopper
{
    // why: the first press waits for this answer before it asks for the second
    private static readonly TimeSpan _commandsWithin = TimeSpan.FromSeconds(1.5);

    /// <inheritdoc />
    public async Task<SessionStopAnswer> Stop(Uri api, string provider, string id, CancellationToken cancellationToken)
    {
        var (status, body) = await Send(HttpMethod.Post, Route(api, provider, id, "stop"), cancellationToken).ConfigureAwait(false);
        if (status is >= 200 and < 300)
        {
            return new SessionStopAnswer(Stopped: true, Gone: string.Equals(Read<SessionStoppedView>(body)?.Outcome, "gone", StringComparison.Ordinal));
        }

        return SessionStopAnswer.Failed(status == 0 ? "Sindri didn't answer"
            : Read<ProblemView>(body) is { Title: { } code, Detail: { Length: > 0 } detail } && code.StartsWith("SND-", StringComparison.Ordinal) ? detail
            : status == 404 ? "this Sindri is older than the app and has no stop route"
            : status.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <inheritdoc />
    public async Task<RunningCommands?> Commands(Uri api, string provider, string id, CancellationToken cancellationToken)
    {
        using var late = new CancellationTokenSource(_commandsWithin, TimeProvider.System);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, late.Token);
        try
        {
            var (status, body) = await Send(HttpMethod.Get, Route(api, provider, id, "commands"), either.Token).ConfigureAwait(false);
            return status == 200 && Read<SessionCommandsView>(body) is { } running ? new RunningCommands(running.Commands, running.More) : null;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    private static Uri Route(Uri api, string provider, string id, string what) => new(api, $"/sindri/sessions/{Uri.EscapeDataString(provider)}/{Uri.EscapeDataString(id)}/{what}");

    // null: the answer of something that isn't Sindri, or of another version
    private static T? Read<T>(byte[] body)
        where T : class =>
        AwJson.Deserialize<T>(body, SindriApiClient.Json) is { IsSuccess: true } read ? read.Value : null;

    // status 0: no answer
    private async Task<(int Status, byte[] Body)> Send(HttpMethod method, Uri route, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(method, route);
            request.Headers.Add("X-Sindri-Caller", "human");
            if (await token.Read(cancellationToken).ConfigureAwait(false) is { } value)
            {
                request.Headers.Add("X-Sindri-Token", value);
            }

            using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            return ((int)response.StatusCode, await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false));
        }
        catch (Exception e) when (e is HttpRequestException or IOException or UnauthorizedAccessException || (e is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return (0, []);
        }
    }
}
