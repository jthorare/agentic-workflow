using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Mate;

/// <content>The sheet that runs the Mate, the questions that wait for it, and the ways to start a message.</content>
internal sealed partial class MateTab
{
    /// <summary>Gets the sheet with the model, the instructions and a restart.</summary>
    public MateOrchestratorViewModel Orchestrator { get; }

    /// <summary>Gets the questions that wait for the Mate.</summary>
    public MateAsksViewModel Asks { get; }

    /// <summary>Gets the messages a tap puts in the box. Nothing is sent before Send.</summary>
    public IReadOnlyList<PhoneChoice> Chips { get; }

    /// <summary>Gets a value indicating whether Start, Restart or "Try again" stands on the page. A Mate that runs as it should has it in the sheet.</summary>
    public bool OffersAction => Mate.ShowsAction && (IsEmpty || ActionIsMain || Mate.IsChecking || !Mate.IsRunning);

    /// <summary>Gets or sets a value indicating whether the page is high enough, for the text size now, for more than the chat; the view sets it.</summary>
    public bool HasRoom
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                Retell();
            }
        }
    } = true;

    /// <summary>Gets a value indicating whether the button of the sheet shows. It makes way for a question, a start, and a terminal that covers the chat.</summary>
    public bool OffersSheet => !Mate.IsAsking && Mate.CanChange && ShowsChat && (HasRoom || IsEmpty || !OffersAction);

    /// <summary>Gets a value indicating whether that button says the model's name. On the closed phone it has an icon, so that one row holds the computer and the buttons.</summary>
    public bool NamesModel => IsWide || IsEmpty;

    /// <summary>Gets a value indicating whether the chips show: over a chat that can be written to, with nothing typed and no question up.</summary>
    public bool ShowsChips => HasRoom && Mate.IsRunning && ShowsChat && ShowsBox
        && !Chat.IsAsking && !Mate.IsStarting && !IsTyping && Chat.Lines.Count > 0 && Chat.Draft.Length == 0;

    /// <summary>Gets a value indicating whether the button of the waiting questions shows.</summary>
    public bool ShowsAsks => Asks.HasAny && HasNewsRoom;

    /// <summary>Gets that button's words; at the largest text only how many, on one line.</summary>
    public string AsksLabel => HasRoom ? Asks.Banner : Asks.Count;

    /// <summary>Gets a value indicating whether the note shows.</summary>
    public bool ShowsNote => Mate.Note is not null && HasNewsRoom;

    // why: not while somebody types or is asked
    private bool HasNewsRoom => !IsTyping && !Mate.IsAsking;

    /// <summary>Puts a message from another tab in the box, after what is typed there. Nothing is sent before Send.</summary>
    /// <param name="request">The message.</param>
    internal void AcceptHandoff(MatePromptContext request)
    {
        Orchestrator.Hide();
        if (!IsWide)
        {
            Open(on: false);
        }

        if (Chat.Draft.Length == 0)
        {
            Chat.Draft = request.Prompt;
        }
        else if (!Chat.Draft.Contains(request.Prompt, StringComparison.Ordinal))
        {
            Chat.Draft = Chat.Draft.TrimEnd() + "\n\n" + request.Prompt;
        }
    }

    private void Retell()
    {
        foreach (var name in (string[])
        [
            nameof(ShowsTerminal), nameof(Tools), nameof(ShowsChat), nameof(BackLabel), nameof(BackName), nameof(ShowsBox),
            nameof(IChatHost.ShowsFoot), nameof(OffersTerminal), nameof(IsEmpty), nameof(Title), nameof(Line), nameof(TerminalIsMain),
            nameof(ActionIsMain), nameof(ChatMayScroll), nameof(ChatLeads), nameof(AskingIsMain), nameof(OffersAction),
            nameof(OffersSheet), nameof(NamesModel), nameof(ShowsChips), nameof(ShowsAsks), nameof(AsksLabel), nameof(ShowsNote),
        ])
        {
            OnChanged(name);
        }
    }
}
