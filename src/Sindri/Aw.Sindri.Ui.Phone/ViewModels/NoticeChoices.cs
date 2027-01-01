using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The switches that hold for every computer: which alerts come, and whether one may answer the Mate while the lock is on.</summary>
internal sealed class NoticeChoices : ObservableObject
{
    private NoticeKinds _kinds = NoticeKinds.All;

    /// <summary>The switches.</summary>
    /// <param name="choose">Saves and sends the alerts that are wanted.</param>
    /// <param name="allowReplies">Changes the Mate's replies; the lock is asked first.</param>
    internal NoticeChoices(Func<NoticeKinds, Task>? choose = null, Func<Task>? allowReplies = null)
    {
        var turn = choose ?? (static _ => Task.CompletedTask);
        ToggleNeedsYou = new PhoneCommand(() => turn(_kinds with { NeedsYou = !_kinds.NeedsYou }));
        TogglePrReady = new PhoneCommand(() => turn(_kinds with { PrReady = !_kinds.PrReady }));
        ToggleMate = new PhoneCommand(() => turn(_kinds with { MateUpdate = !_kinds.MateUpdate }));
        ToggleReplies = new PhoneCommand(allowReplies ?? (static () => Task.CompletedTask));
    }

    /// <summary>Gets a value indicating whether a waiting question sends an alert.</summary>
    public bool NeedsYou => _kinds.NeedsYou;

    /// <summary>Gets a value indicating whether a ready pull request sends one.</summary>
    public bool PrReady => _kinds.PrReady;

    /// <summary>Gets a value indicating whether a question to the Mate sends one.</summary>
    public bool Mate => _kinds.MateUpdate;

    /// <summary>Gets a value indicating whether the Mate can be answered from a notification while the lock is on.</summary>
    public bool Replies { get; private set; }

    /// <summary>Gets a value indicating whether the lock is on, which is when <see cref="Replies"/> matters.</summary>
    public bool AsksReplies { get; private set; }

    /// <summary>Gets what the first switch does.</summary>
    public PhoneCommand ToggleNeedsYou { get; }

    /// <summary>Gets what the second switch does.</summary>
    public PhoneCommand TogglePrReady { get; }

    /// <summary>Gets what the third switch does.</summary>
    public PhoneCommand ToggleMate { get; }

    /// <summary>Gets what the switch for replies does.</summary>
    public PhoneCommand ToggleReplies { get; }

    /// <summary>Puts in what is saved. Each is told every time: a tap has moved the knob by itself.</summary>
    /// <param name="data">The phone's settings.</param>
    internal void Show(PhoneData data)
    {
        (_kinds, Replies, AsksReplies) = (data.Notices, data.MateReplies, data.LockOn);
        foreach (var name in (string[])[nameof(NeedsYou), nameof(PrReady), nameof(Mate), nameof(Replies), nameof(AsksReplies)])
        {
            OnChanged(name);
        }
    }
}
