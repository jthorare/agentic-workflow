using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What the Notifications page's buttons do.</summary>
/// <param name="TurnOn">Asks the phone and turns them on; says what the phone allows then.</param>
/// <param name="TurnOff">Turns them off.</param>
/// <param name="TryAgain">Tells the connected computer again.</param>
/// <param name="OpenSettings">Opens the app's page in the phone's Settings.</param>
/// <param name="Back">What Computers does.</param>
internal sealed record NoticeActions(Func<Task<NoticePermission>> TurnOn, Func<Task> TurnOff, Func<Task> TryAgain, Action OpenSettings, Action Back);
