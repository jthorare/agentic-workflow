namespace Aw.Sindri.Ui.Phone.Platform;

/// <summary>
/// The app's clock, with the phone it runs on, so that whoever writes a time of day knows how this phone writes one. The app wraps the head's clock in it, and every
/// screen gets this one. <see cref="ViewModels.PhoneTime.Of"/> reads it.
/// </summary>
internal sealed class PhoneClock(TimeProvider inner, IPhoneSystem system) : TimeProvider
{
    internal IPhoneSystem Phone { get; } = system;

    public override TimeZoneInfo LocalTimeZone => inner.LocalTimeZone;

    public override long TimestampFrequency => inner.TimestampFrequency;

    public override DateTimeOffset GetUtcNow() => inner.GetUtcNow();

    public override long GetTimestamp() => inner.GetTimestamp();

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => inner.CreateTimer(callback, state, dueTime, period);
}
