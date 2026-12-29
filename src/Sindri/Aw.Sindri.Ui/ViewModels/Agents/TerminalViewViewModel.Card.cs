#pragma warning disable MA0182 // see TerminalViewViewModel.cs
namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>The terminal view (continued): the card and the banner, their words, their buttons and what a press does.</summary>
internal sealed partial class TerminalViewViewModel
{
    public bool CanCopyResume => (State is TerminalState.Ended or TerminalState.CantAttach or TerminalState.Gone || IsStuck) && Resume.Length > 0;

    private string Resume => Target is not { } t ? string.Empty : t.ResumeCommand.Length > 0 ? t.ResumeCommand : Acts?.ResumeOf?.Invoke(t.Key) ?? string.Empty;

    public bool CanJump => State == TerminalState.CantAttach || IsStuck;

    /// <summary>The card's reason: why a terminal can't attach, or that tmux is gone.</summary>
    public string CardReason =>
        State == TerminalState.CantAttach
            ? Target is { CantAttachReason.Length: > 0 } t ? t.CantAttachReason : Labels.TerminalNoPane
            : State == TerminalState.Gone ? Labels.TerminalSessionGone
            : IsStuck ? Labels.TerminalStillCantTell(NotReached)
            : State == TerminalState.CantTell ? Labels.TerminalCantTellReason : string.Empty;

    /// <summary>The card's last screen: the transcript's tail.</summary>
    public string CardTail => State == TerminalState.CantAttach ? Target?.TailText ?? string.Empty : string.Empty;

    /// <summary>The buttons of the card or banner in this state, in Tab order; empty when the state has none.</summary>
    public IReadOnlyList<TerminalCardButton> CardButtons => State switch
    {
        TerminalState.CantReachSindri => [TerminalCardButton.RetryNow],
        TerminalState.CantTell => [TerminalCardButton.RetryNow, .. If(CanJump, TerminalCardButton.Jump), .. If(CanCopyResume, TerminalCardButton.CopyResume)],
        TerminalState.TakenOver => [TerminalCardButton.TakeItBack],
        TerminalState.CantAttach => [TerminalCardButton.Jump, .. If(CanCopyResume, TerminalCardButton.CopyResume)],
        TerminalState.Gone => [.. If(CanCopyResume, TerminalCardButton.CopyResume), .. If(CanRemoveWorktree, TerminalCardButton.RemoveWorktree)],
        TerminalState.Ended => [.. If(CanCopyResume, TerminalCardButton.CopyResume), .. If(CanRemoveWorktree, TerminalCardButton.RemoveWorktree), .. If(CanDiscardSession, TerminalCardButton.DiscardSession)],
        TerminalState.Connecting or TerminalState.Reconnecting or TerminalState.Starting or TerminalState.Attached => [],
        _ => [],
    };

    /// <summary>The card as the view draws it, buttons with their focus ring.</summary>
    public IReadOnlyList<TerminalCardButtonItem> CardButtonItems => [.. CardButtons.Select((b, i) => new TerminalCardButtonItem(b, ButtonLabel(b), Side == TerminalSide.Card && i == FocusedButton))];

    /// <summary>True when a card sits over the pane (Can't reach, open in another window, Can't attach, Gone).</summary>
    public bool HasCard => State is TerminalState.CantTell or TerminalState.CantReachSindri or TerminalState.TakenOver or TerminalState.CantAttach or TerminalState.Gone;

    /// <summary>True when the ended banner sits under the frozen screen.</summary>
    public bool HasBanner => State == TerminalState.Ended;

    /// <summary>The card's heading: the state word.</summary>
    public string CardTitle => HasCard ? StateWord : string.Empty;

    /// <summary>The card's sentence under the heading.</summary>
    public string CardBody => State == TerminalState.CantReachSindri ? (_refused ? Labels.TerminalTokenRefused + " " : string.Empty) + Labels.TerminalEscCloses + "." : CardReason;

    /// <summary>The index in <see cref="CardButtons"/> that has focus while <see cref="TerminalSide.Card"/> does.</summary>
    public int FocusedButton { get; private set; }

    /// <summary>The label of a card button.</summary>
    /// <param name="button">The button.</param>
    /// <returns>Its words.</returns>
    public static string ButtonLabel(TerminalCardButton button) => button switch
    {
        TerminalCardButton.RetryNow => Labels.TerminalRetryNow,
        TerminalCardButton.TakeItBack => Labels.TerminalTakeItBack,
        TerminalCardButton.Jump => Labels.TerminalJump,
        TerminalCardButton.CopyResume => Labels.TerminalCopyResume,
        TerminalCardButton.RemoveWorktree => Labels.TerminalRemoveWorktree,
        TerminalCardButton.DiscardSession => Labels.TerminalDiscardSession,
        _ => string.Empty,
    };

    /// <summary>Presses a card button (a click, or Enter on the focused one).</summary>
    /// <param name="button">The button.</param>
    public void Press(TerminalCardButton button)
    {
        switch (button)
        {
            case TerminalCardButton.RetryNow:
                RetryNow();
                break;
            case TerminalCardButton.TakeItBack:
                TakeItBack();
                break;
            case TerminalCardButton.Jump:
                _ = Jump(CancellationToken.None);
                break;
            case TerminalCardButton.CopyResume:
                _ = CopyResume(CancellationToken.None);
                break;
            case TerminalCardButton.RemoveWorktree:
                _ = RemoveWorktree(CancellationToken.None);
                break;
            case TerminalCardButton.DiscardSession:
                DiscardSession();
                break;
            default:
                break;
        }
    }

    // why: the answer is about the target the button was on; a pane that moved on meanwhile says nothing of it
    private async Task Jump(CancellationToken cancellationToken)
    {
        if (Target is not { } target)
        {
            return;
        }

        var version = TargetVersion;
        ActNote = Labels.RexOpening;
        var why = Acts is null ? Labels.TerminalNoJump : await Acts.Jump(target, cancellationToken).ConfigureAwait(true);
        if (version == TargetVersion)
        {
            ActNote = why ?? string.Empty;
        }
    }

    private async Task CopyResume(CancellationToken cancellationToken)
    {
        var command = Resume;
        var version = TargetVersion;
        var copied = command.Length > 0 && Acts?.Clipboard is { } clipboard && await clipboard.SetText(command, cancellationToken).ConfigureAwait(true);
        if (version == TargetVersion)
        {
            ActNote = copied ? Labels.Copied : Labels.TerminalCopyFailed;
        }
    }

    /// <summary>The page learned more about the shown session (how to resume it): the buttons are drawn again.</summary>
    internal void ActsChanged() => ButtonsChanged();

    private static TerminalCardButton[] If(bool can, TerminalCardButton button) => can ? [button] : [];
}
