using Aw.RemoteLink.Core;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What the buttons of the link's screens do.</summary>
/// <param name="Stop">Cancel, and 'Doesn't match'.</param>
/// <param name="Trust">'It matches'.</param>
/// <param name="Retry">"Try again" over the dimmed tabs.</param>
/// <param name="Act">A failure's button.</param>
/// <param name="Computers">Back to the list; the link stays as it is.</param>
/// <param name="AsksForLocalNetwork">Whether the phone lets an app on the local network only after the person said yes.</param>
/// <param name="HasNetwork">Whether the phone has a network now; for words only.</param>
/// <param name="Sent">What is known about a password that went to the computer that answers.</param>
/// <param name="Pages">Makes a computer's tabs.</param>
/// <param name="Live">Makes what keeps them current.</param>
/// <param name="Clock">Times how long the link has been away.</param>
/// <param name="PageChanged">Another page of the connected computer is up.</param>
internal sealed record LinkTaps(
    Func<Task> Stop, Func<Task> Trust, Func<Task> Retry, Func<FailureAction, Task> Act, Action Computers, Func<bool> AsksForLocalNetwork, Func<bool> HasNetwork, Func<Computer, PasswordTrace> Sent, Func<Computer, Func<Uri>, Action<PhonePage>, IReadOnlyList<PhonePage>> Pages, Func<Computer, Func<Uri>, Func<Task<long>>, LiveReads> Live, TimeProvider Clock, Action PageChanged);
