using System.Collections.Frozen;
using Aw.Sindri.Core.Doctor;

namespace Aw.Sindri.Infrastructure.PhonePush;

/// <summary>Doctor's 'remote:push' line: off (no Apple key), on, or why a notification would not get through, with the fix for that cause. It asks Apple nothing.</summary>
/// <param name="keys">The owner's key.</param>
/// <param name="refusal">Why the last send to a phone didn't get through.</param>
internal sealed class PushDoctorChecks(ApplePushKeys keys, ApplePushRefusal refusal) : IDoctorChecks
{
    internal const string Name = "remote:push";

    private const string Network = "check that this computer reaches api.push.apple.com on port 443; the next notification tries again";

    private const string Address = "open the app on the phone, so that it gives its address again";

    private const string Account = "check keyId and teamId in key.json against the key in the Apple developer account, and this computer's clock";

    private const string Topic = "check that topic in key.json is the app's bundle id and that the key's team owns it";

    private const string Busy = "nothing to change: Apple was busy, and the next notification tries again";

    private const string Environment = "the key is for one of Apple's two services only: make a key in the Apple developer account that allows both";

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
        ["BadEnvironmentKeyInToken"] = Environment,
        ["BadEnvironmentKeyIdInToken"] = Environment,
        ["TooManyRequests"] = Busy,
        ["TooManyProviderTokenUpdates"] = Busy,
        ["InternalServerError"] = Busy,
        ["ServiceUnavailable"] = Busy,
        ["Shutdown"] = Busy,
        ["KeyNotUsable"] = "check the files in the apns folder of Sindri's home",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    public ValueTask<IReadOnlyList<DoctorCheck>> Run(CancellationToken cancellationToken) => ValueTask.FromResult<IReadOnlyList<DoctorCheck>>([Row()]);

    private DoctorCheck Row()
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

        var reasons = refusal.Read();
        return reasons.Count > 0
            ? new DoctorCheck(Name, CheckState.Warn, "the last notification to a phone didn't get through: " + string.Join(", ", reasons), FixFor(reasons))
            : new DoctorCheck(Name, CheckState.Ok, "on: the Apple key can sign", Fix: null);
    }

    private static string FixFor(IReadOnlyList<string> reasons) => string.Join("; ", reasons
        .Select(static r => _fixes.GetValueOrDefault(r) ?? "look up Apple's answer in its list of notification error reasons")
        .Distinct(StringComparer.Ordinal));
}
