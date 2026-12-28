using Aw.Sindri.Core.Doctor;

namespace Aw.Sindri.Infrastructure.PhonePush;

/// <summary>Doctor's 'remote:push' line: off (no Apple key), on, or why a notification would not get through. It asks Apple nothing.</summary>
/// <param name="keys">The owner's key.</param>
/// <param name="refusal">Why the last send didn't get through.</param>
internal sealed class PushDoctorChecks(ApplePushKeys keys, ApplePushRefusal refusal) : IDoctorChecks
{
    internal const string Name = "remote:push";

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

        return refusal.Read() is { } reason
            ? new DoctorCheck(Name, CheckState.Warn, "the last notification didn't get through: " + reason, "check key.json and the key against the Apple developer account; the line clears when a notification gets through")
            : new DoctorCheck(Name, CheckState.Ok, "on: the Apple key can sign", Fix: null);
    }
}
