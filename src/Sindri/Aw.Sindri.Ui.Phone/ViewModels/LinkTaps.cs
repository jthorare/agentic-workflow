using Aw.RemoteLink.Core;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What the buttons of the link's screens do.</summary>
/// <param name="Stop">Cancel, and 'Doesn't match'.</param>
/// <param name="Trust">'It matches'.</param>
/// <param name="Retry">Retry over the dimmed tabs.</param>
/// <param name="Act">A failure's button.</param>
/// <param name="Computers">Back to the list; the link stays as it is.</param>
/// <param name="AsksForLocalNetwork">Whether the phone lets an app on the local network only after the person said yes.</param>
/// <param name="Sent">What is known about a password that went to the computer that answers.</param>
/// <param name="Wall">Makes the Live Wall tab.</param>
internal sealed record LinkTaps(
    Func<Task> Stop, Func<Task> Trust, Func<Task> Retry, Func<FailureAction, Task> Act, Action Computers, Func<bool> AsksForLocalNetwork, Func<Computer, PasswordTrace> Sent, Func<Computer, Func<Uri>, NeedsYouViewModel> NeedsYou, Func<Computer, Func<Uri>, BoardsViewModel> Boards, Func<Computer, Func<Uri>, Func<Task<long>>, LiveReads> Live, Func<Computer, Func<Uri>, WallViewModel> Wall);
