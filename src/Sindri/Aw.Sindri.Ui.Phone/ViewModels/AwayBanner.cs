namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Empty: it only carries whether the phone has a network.</summary>
/// <param name="hasNetwork">Whether the phone has a network now.</param>
/// <param name="clock">Not used yet.</param>
/// <param name="tryNow">Not used yet.</param>
internal sealed class AwayBanner(Func<bool>? hasNetwork = null, TimeProvider? clock = null, Func<Task>? tryNow = null)
{
    internal Func<bool>? HasNetwork { get; } = hasNetwork;

    internal TimeProvider? Clock { get; } = clock;

    internal Func<Task>? Try { get; } = tryNow;
}
