using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.Tests.Support;

/// <summary>The phone around the app, in memory.</summary>
internal sealed class FakePhoneSystem : IPhoneSystem
{
    public bool AsksForLocalNetwork { get; set; }

    public bool HasNetwork { get; set; } = true;

    public bool Uses24HourClock { get; set; }

    public bool DayBeforeMonth { get; set; }

    public event EventHandler? NetworkChanged;

    internal int SettingsOpened { get; private set; }

    public void OpenSettings() => SettingsOpened++;

    internal List<(string Words, bool Interrupts)> Announced { get; } = [];

    public void Announce(string words, bool interrupts) => Announced.Add((words, interrupts));

    internal void ChangeNetwork() => NetworkChanged?.Invoke(this, EventArgs.Empty);
}
