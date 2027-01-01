using Aw.Sindri.Core.PhonePush;

namespace Aw.Sindri.Infrastructure.PhonePush;

/// <summary>
/// <see cref="IPhonePush"/> straight to Apple over HTTP/2. A 429, a 5xx or no answer is tried again, with longer waits, for 10 minutes.
/// It logs nothing and no outcome holds the address, which is in the request's path.
/// </summary>
/// <param name="keys">The owner's key.</param>
/// <param name="refusal">Keeps why the last send to each phone didn't get through.</param>
/// <param name="http">The client; it follows no redirect.</param>
/// <param name="hosts">Apple's servers.</param>
/// <param name="clock">Ages the signed note and paces the tries.</param>
internal sealed class ApplePush(ApplePushKeys keys, ApplePushRefusal refusal, HttpClient http, ApplePushHosts hosts, TimeProvider clock) : IPhonePush
{
    private static readonly TimeSpan _giveUpAfter = TimeSpan.FromMinutes(10);

    private static readonly TimeSpan _firstWait = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan _longestWait = TimeSpan.FromMinutes(4);

    private readonly ApplePushSigner _signer = new(clock);

    public async ValueTask<PushOutcome> Send(PushAddress address, PushNote note, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(note);
        Check(note);
        if (address.DeviceToken.Length == 0 || !address.DeviceToken.All(char.IsAsciiHexDigit))
        {
            return new PushOutcome(PushResult.Failed, "BadDeviceToken");
        }

        var read = keys.Read();
        if (read.Key is not { } key)
        {
            return read.Problem is null ? new PushOutcome(PushResult.Off) : new PushOutcome(PushResult.Failed, "KeyNotUsable");
        }

        var outcome = await Deliver(key, address, note, cancellationToken).ConfigureAwait(false);
        if (outcome.Result == PushResult.Failed)
        {
            refusal.Write(address, outcome.Reason ?? "Unknown");
        }
        else
        {
            refusal.Clear(address);
        }

        return outcome;
    }

    public bool CanSend() => keys.Read().Key is not null;

    public void Keep(IReadOnlyCollection<PushAddress> addresses) => refusal.Keep(addresses);

    private static void Check(PushNote note)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(note.Waiting, nameof(note));
        if (note.Tap.Length is 0 or > 50 || !note.Tap.All(static c => char.IsAsciiLetterOrDigit(c) || c == '-'))
        {
            throw new ArgumentException("The word a tap brings back is 1 to 50 letters, digits or hyphens", nameof(note));
        }
    }

    private async ValueTask<PushOutcome> Deliver(ApplePushKey key, PushAddress address, PushNote note, CancellationToken cancellationToken)
    {
        var started = clock.GetTimestamp();   // why: not the time of day, which can be set back
        var wait = _firstWait;
        var renewed = false;
        while (true)
        {
            var signed = _signer.For(key);
            var answer = await Post(key, signed, address, note, cancellationToken).ConfigureAwait(false);
            if (note.Category == PushCategory.WidgetRefresh)
            {
                return answer.Outcome;   // retrying a silent hint would exceed the per-device budget
            }

            if (!renewed && string.Equals(answer.Outcome.Reason, "ExpiredProviderToken", StringComparison.Ordinal) && _signer.Renew(signed))
            {
                renewed = true;
                continue;
            }

            if (!answer.Again || clock.GetElapsedTime(started) + wait > _giveUpAfter)
            {
                return answer.Outcome;
            }

            refusal.Write(address, answer.Outcome.Reason ?? "Unknown");   // why: the tries take 10 minutes, and doctor says the cause at once
            await Task.Delay(wait, clock, cancellationToken).ConfigureAwait(false);
            wait = wait * 2 < _longestWait ? wait * 2 : _longestWait;
        }
    }

    private async ValueTask<ApplePushAnswer> Post(ApplePushKey key, string signed, PushAddress address, PushNote note, CancellationToken cancellationToken)
    {
        var host = address.Environment == PushEnvironment.Sandbox ? hosts.Sandbox : hosts.Production;
        using var request = ApplePushRequest.Build(new Uri(host, "/3/device/" + address.DeviceToken), note, key.Topic, signed, clock.GetUtcNow());
        try
        {
            using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            return await ApplePushAnswer.Read(response, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
            return new ApplePushAnswer(new PushOutcome(PushResult.Failed, "Unreachable"), Again: true);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new ApplePushAnswer(new PushOutcome(PushResult.Failed, "NoAnswer"), Again: true);
        }
    }
}
