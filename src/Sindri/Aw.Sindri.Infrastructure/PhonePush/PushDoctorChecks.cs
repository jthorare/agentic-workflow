using System.Collections.Frozen;
using System.Globalization;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.PhonePush;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Infrastructure.PhonePush;

/// <summary>Doctor's 'remote:push' line: off (no Apple key), on, or why a notification would not get through, with the fix for that cause. It asks Apple nothing.</summary>
/// <param name="keys">The owner's key.</param>
/// <param name="refusal">Why the last send to a phone didn't get through.</param>
/// <param name="store">The paired phones, their addresses and whether remote access is on.</param>
/// <param name="clock">Says which phones are live.</param>
internal sealed class PushDoctorChecks(ApplePushKeys keys, ApplePushRefusal refusal, IPairedDeviceStore store, TimeProvider clock) : IDoctorChecks
{
    internal const string Name = "remote:push";

    private const string Network = "check that this computer reaches api.push.apple.com on port 443; the next notification tries again";

    private const string Address = "open the app on the phone, so that it gives its address again; " +
        "when it stays, the address is for the other service of Apple " +
        "(a build from Xcode uses sandbox, a TestFlight build production) or topic in key.json is another app's";

    private const string Account = "check keyId and teamId in key.json against the key in the Apple developer account, and this computer's clock; " +
        "a key that was revoked there is refused too, so make a new one";

    private const string Topic = "check that topic in key.json is the app's bundle id and that the key's team owns it";

    private const string Rights = "check in the Apple developer account that the key may send notifications to this app";

    private const string Busy = "nothing to change: Apple was busy, and the next notification tries again";

    private const string OneService = "the key is for one of Apple's two services only: make a key in the Apple developer account that allows both";

    // why: the reason is Apple's word or ours, and each has its own cause; a word that isn't here has no known one
    private static readonly FrozenDictionary<string, string> _fixes = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Unreachable"] = Network,
        ["NoAnswer"] = Network,
        ["BadDeviceToken"] = Address,
        ["DeviceTokenNotForTopic"] = Topic,
        ["BadTopic"] = Topic,
        ["TopicDisallowed"] = Topic,
        ["MissingTopic"] = Topic,
        ["InvalidProviderToken"] = Account,
        ["MissingProviderToken"] = Account,
        ["ExpiredProviderToken"] = Account,
        ["Forbidden"] = Rights,
        ["BadEnvironmentKeyInToken"] = OneService,
        ["BadEnvironmentKeyIdInToken"] = OneService,
        ["TooManyRequests"] = Busy,
        ["TooManyProviderTokenUpdates"] = Busy,
        ["InternalServerError"] = Busy,
        ["ServiceUnavailable"] = Busy,
        ["Shutdown"] = Busy,
        ["KeyNotUsable"] = "check the files in the apns folder of Sindri's home",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    public async ValueTask<IReadOnlyList<DoctorCheck>> Run(CancellationToken cancellationToken) => [await Row(cancellationToken).ConfigureAwait(false)];

    private async ValueTask<DoctorCheck> Row(CancellationToken cancellationToken)
    {
        var read = keys.Read();
        if (read.Problem is { } problem)
        {
            return new DoctorCheck(Name, CheckState.Warn, "notifications to the phone can't be sent: " + problem, read.Fix);
        }

        if (read.Key is null)
        {
            return new DoctorCheck(Name, CheckState.Ok, "off: no Apple key at " + keys.KeyPath, Fix: null);
        }

        var state = await store.State(cancellationToken).ConfigureAwait(false);
        if (state.IsSuccess && !state.Value.Enabled)
        {
            return new DoctorCheck(Name, CheckState.Ok, "on hold: remote access is off, so nothing is sent (turn it on: sindri remote on)", Fix: null);
        }

        var devices = await store.Devices(cancellationToken).ConfigureAwait(false);
        if (devices.IsSuccess && devices.Value.Any(d => d.PushExpired && d.LiveAt(clock.GetUtcNow())))
        {
            return new DoctorCheck(Name, CheckState.Warn, "Apple revoked a phone registration (Unregistered)",
                "open Sindri on the phone to register for notifications again");
        }

        var reasons = refusal.Read();
        return reasons.Count > 0
            ? new DoctorCheck(Name, CheckState.Warn, "the last notification to a phone didn't get through: " + string.Join(", ", reasons), FixFor(reasons))
            : await Ready(cancellationToken).ConfigureAwait(false);
    }

    // why: a key alone sends nothing, and nothing else says that no phone gave an address
    private async ValueTask<DoctorCheck> Ready(CancellationToken cancellationToken)
    {
        const string On = "on: the Apple key can sign";
        var targets = await store.PushTargets(cancellationToken).ConfigureAwait(false);
        if (targets.IsError)
        {
            return new DoctorCheck(Name, CheckState.Warn, On + ", but the phones can't be read: " + targets.Error.Message,
                "sindri doctor again; when it stays, sindri restart");
        }

        var now = clock.GetUtcNow();
        var live = targets.Value.Where(t => t.Device.LiveAt(now)).Select(static t => t.Address).ToList();
        if (live.Count == 0)
        {
            return new DoctorCheck(Name, CheckState.Warn, "the Apple key can sign, but no paired phone has given an address, so nothing is sent",
                "in the phone app: Computers, Notifications, turn this computer on");
        }

        var sandbox = live.Count(static a => a.Environment == PushEnvironment.Sandbox);
        return new DoctorCheck(Name, CheckState.Ok,
            string.Create(CultureInfo.InvariantCulture, $"{On}; phone addresses: {sandbox} sandbox, {live.Count - sandbox} production"), Fix: null);
    }

    private static string FixFor(IReadOnlyList<string> reasons) => string.Join("; ", reasons
        .Select(static r => _fixes.GetValueOrDefault(r) ?? "look up Apple's answer in its list of notification error reasons")
        .Distinct(StringComparer.Ordinal));
}
