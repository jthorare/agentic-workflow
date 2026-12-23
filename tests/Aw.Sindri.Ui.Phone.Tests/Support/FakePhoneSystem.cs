using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.Tests.Support;

/// <summary>The phone around the app, in memory.</summary>
internal sealed class FakePhoneSystem : IPhoneSystem
{
    public bool AsksForLocalNetwork { get; set; }

    internal int SettingsOpened { get; private set; }

    public void OpenSettings() => SettingsOpened++;
}
