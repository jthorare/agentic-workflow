using System.Collections.ObjectModel;
using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Mate;

/// <summary>
/// The chat with the Mate (issue 5668): what its transcript says, and what you send into it. A text keeps one id, so a send whose answer got lost can be tapped again
/// and the Mate never gets it twice; nothing is sent again by itself. It reads every second while something is on its way, else every five, and only while it is seen.
/// </summary>
internal sealed class MateChat : ObservableObject
{
    /// <summary>The chat over its ports.</summary>
    /// <param name="read">Reads what came after a place in a conversation.</param>
    /// <param name="send">Sends one message.</param>
    /// <param name="clock">Times the reads and dates the ids.</param>
    internal MateChat(Func<long?, string?, CancellationToken, Task<Result<MateMessagesView>>> read, Func<MateMessageBody, CancellationToken, Task<Result<MateMessageResult>>> send, TimeProvider clock) =>
        throw new NotSupportedException($"{read} {send} {clock}");

    public ObservableCollection<object> Lines { get; } = [];

    public string Draft { get; set; } = string.Empty;

    public bool CanSend => false;

    public string? Note => null;

    public string? Status => null;

    public bool HasChat => false;

    public bool IsWorking => false;

    public bool IsAsking => false;

    public bool IsOff { get; set; }

    public bool HasNew { get; set; }

    public PhoneCommand Send { get; } = new(static () => { });

    internal void Shown(bool on) => throw new NotSupportedException($"{on}");
}
