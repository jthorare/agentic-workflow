using Aw.Sindri.Ui.ViewModels.Settings;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>Settings' banner switch in the shell (<see cref="ShellViewModel"/>, continued): read when Settings opens and while it is shown.</summary>
internal sealed partial class ShellViewModel
{
    public BannerSwitchViewModel Banners => field ??= new BannerSwitchViewModel(Health.ApiUrl, _api, _clock);
}
