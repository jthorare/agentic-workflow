using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// One card of a board. Its texts come from issues, pull requests and agents, and are shown as plain text. It stays the same object, and so the same drawing with
/// its focus and cursor, while what Sindri says about it changes.
/// </summary>
internal sealed class PhoneBoardCard : ObservableObject, IListed
{
    private readonly CardTaps _taps;
    private Uri? _issuePage;
    private string? _waits;
    private bool _notesOpen;

    /// <summary>A card.</summary>
    /// <param name="facts">What Sindri says about it.</param>
    /// <param name="talk">Its replies, or null for a card that Sindri only shows.</param>
    /// <param name="taps">What its buttons do.</param>
    internal PhoneBoardCard(CardFacts facts, CardTalk? talk, CardTaps taps)
    {
        (Facts, Talk, _taps) = (facts, talk, taps);
        (Moves, Links, NoteLinks) = (MovesOf(facts), LinksOf(), NoteLinksOf(facts));
        ShowNotes = new PhoneCommand(OpenNotes);
        OpenTerminal = new PhoneCommand(() => _taps.Terminal(this));
        AnswerThere = new PhoneCommand(() => _taps.NeedsYou(_waits));
        talk?.PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(CardTalk.Question), StringComparison.Ordinal))
            {
                Asks();
            }

            Tell(nameof(HasTalk));
        };
    }

    /// <summary>Gets its life, its status, its run, its pull request and its subtasks.</summary>
    public CardLook Face => Facts.Look;

    string? IListed.Detail => Face.Rail.Count == 0 ? null : Face.RailText;

    string? IListed.DetailSpoken => Face.Rail.Count == 0 ? null : Face.RailSpoken;

    /// <summary>Gets a value indicating whether Sindri keeps it, so that a person can change it.</summary>
    public bool IsStored => Facts.Stored is not null;

    /// <summary>Gets a value indicating whether its pull request can be shown in Reviews.</summary>
    public bool CanReview => Face.Pull is not null && _taps.CanReview();

    /// <summary>Gets a value indicating whether a merge can be asked for.</summary>
    public bool CanMerge => IsStored && Face.Pull is { IsOpen: true };

    /// <summary>Gets what the button about its automation says.</summary>
    public string HandsOffLabel => Facts.Stored is { HandsOff: true } ? "Hand back to automation" : "Take out of automation";

    public PhoneCommand Review => field ??= new PhoneCommand(() => { if (Face.Pull is { } pull) { _taps.Review(pull); } });

    public PhoneCommand Merge => field ??= Sheet(CardSheetKind.Merge);

    public PhoneCommand Edit => field ??= Sheet(CardSheetKind.Edit);

    public PhoneCommand AddLink => field ??= Sheet(CardSheetKind.Link);

    public PhoneCommand Proof => field ??= Sheet(CardSheetKind.Proof);

    public PhoneCommand Remove => field ??= Sheet(CardSheetKind.Remove);

    public PhoneCommand HandsOff => field ??= new PhoneCommand(() => _taps.HandsOff(this));

    public PhoneCommand AskMate => field ??= new PhoneCommand(() => _taps.Mate(this));

    /// <inheritdoc />
    public string Id => Facts.Id;

    /// <inheritdoc />
    // why: Linear takes 255 characters and no more, so a title that long which stops in the middle of a sentence was cut there
    public string Title => Facts.Title.Length >= 255 && char.IsLetterOrDigit(Facts.Title[^1]) ? Facts.Title + "\u2026" : Facts.Title;

    /// <summary>Gets the issue, the pull request, its checks and a run.</summary>
    public IReadOnlyList<PhoneChip> Chips => Facts.Chips;

    string IListed.Summary => string.Join(" · ", Chips.Select(static c => c.Text));

    /// <summary>Gets where its run stands, or null.</summary>
    public string? Line => Facts.Line;

    /// <summary>Gets the notes saved on the card, or null. To read only.</summary>
    public string? Notes => Facts.Notes;

    /// <summary>Gets the notes on the screen: the start of very long ones, until a tap.</summary>
    public string? NotesShown => !_notesOpen && Notes is { } notes ? LongText.Start(notes) : Notes;

    /// <summary>Gets a value indicating whether only their start shows.</summary>
    public bool HasMoreNotes => !_notesOpen && Notes is { } notes && LongText.IsLong(notes);

    /// <summary>Gets what shows the rest of the notes. They stay open as long as the card is kept, over every read.</summary>
    public PhoneCommand ShowNotes { get; }

    /// <summary>Gets the failure and copy action for the link tapped under the notes.</summary>
    public LinkNote NoteLink { get; } = new();

    /// <summary>Gets the HTTPS pages named in the notes.</summary>
    public IReadOnlyList<CardLink> NoteLinks { get; private set; }

    /// <summary>Gets the columns it can move to; none for a card that Sindri only shows.</summary>
    public IReadOnlyList<PhoneChoice> Moves { get; private set; }

    /// <summary>Gets a value indicating whether the card can be moved.</summary>
    public bool CanMove => Moves.Count > 0;

    /// <summary>Gets a value indicating whether Sindri said all this in this run of the app, so that it can be changed. False for a card that this phone kept.</summary>
    public bool IsConfirmed { get; private set => Set(ref field, value); } = true;

    /// <summary>Gets its replies, or null.</summary>
    public CardTalk? Talk { get; }

    /// <summary>Gets a value indicating whether its replies have anything to show. While a question waits, they may have nothing.</summary>
    public bool HasTalk => Talk is { IsBlank: false };

    /// <summary>Gets its web pages.</summary>
    public IReadOnlyList<CardLink> Links { get; private set; }

    /// <summary>Gets what stands under a link that didn't open.</summary>
    public LinkNote Link { get; } = new();

    /// <summary>Gets what its agent waits for an answer to, or null.</summary>
    public string? Question => Talk?.Question ?? Facts.Question;

    /// <summary>Gets a value indicating whether Needs You has its question.</summary>
    public bool IsInNeedsYou => _waits is not null || Talk?.Question is not null;

    /// <summary>Gets a value indicating whether an agent works on it now, with a terminal to open.</summary>
    public bool HasTerminal => Session is not null;

    /// <summary>Gets what the button to that session says.</summary>
    public string OpenLabel => Session is { HasChat: true } ? "Open chat" : "Open terminal";

    /// <summary>Gets a value indicating whether there is anything to open.</summary>
    public bool HasActions => HasTerminal || Links.Count > 0;

    /// <summary>Gets what shows that session: its page with chat and terminal, or its terminal alone.</summary>
    public PhoneCommand OpenTerminal { get; }

    /// <summary>Gets what shows its question in Needs You.</summary>
    public PhoneCommand AnswerThere { get; }

    /// <summary>Gets what the last read said.</summary>
    internal CardFacts Facts { get; private set; }

    /// <summary>Gets the live session of its agent, or null.</summary>
    internal WallTarget? Session { get; private set; }

    /// <summary>Gets the name, given by Sindri's seat or run, that the session was found under; null for a linked session.</summary>
    internal string? NamedBy { get; private set; }

    /// <summary>Gets the number of the newest look for a session.</summary>
    internal int Look { get; private set; }

    /// <summary>Starts a look for a session; an older one no longer counts.</summary>
    /// <returns>Its number.</returns>
    internal int NewLook() => ++Look;

    /// <summary>Takes a session that was found under a name off the card.</summary>
    internal void ForgetNamed()
    {
        if (NamedBy is not null)
        {
            ShowSession(session: null);
        }
    }

    /// <summary>Takes over what a read says. What reads the same keeps its drawing.</summary>
    /// <param name="facts">The read.</param>
    internal void Show(CardFacts facts)
    {
        var old = Facts;
        Facts = (facts.Chips.SequenceEqual(old.Chips) ? facts with { Chips = old.Chips } : facts)
            with
        { Look = facts.Look == old.Look ? old.Look : facts.Look, };
        if (!string.Equals(facts.LiveSession, old.LiveSession, StringComparison.Ordinal))
        {
            // why: a look under way asked for the old launch
            _ = NewLook();
            ShowSession(session: null);
        }

        if (!facts.MoveTo.SequenceEqual(old.MoveTo, StringComparer.Ordinal))
        {
            Moves = MovesOf(facts);
            Tell(nameof(Moves), nameof(CanMove));
        }

        if (!string.Equals(facts.Issue, old.Issue, StringComparison.Ordinal))
        {
            _issuePage = null;
        }

        ShowLinks();
        ShowNoteLinks(old.Notes);
        Tell(nameof(Title), nameof(Line), nameof(Notes), nameof(NotesShown), nameof(HasMoreNotes));
        if (!ReferenceEquals(Facts.Chips, old.Chips))
        {
            Tell(nameof(Chips));
        }

        if (!ReferenceEquals(Facts.Look, old.Look))
        {
            Tell(nameof(Face));
        }

        Tell(nameof(CanReview), nameof(CanMerge), nameof(HandsOffLabel));
        Asks();
    }

    /// <summary>The board on the screen is one that this phone kept, or was read.</summary>
    /// <param name="kept">Whether it was kept.</param>
    internal void ShowKept(bool kept)
    {
        if (IsConfirmed != kept)
        {
            return;   // why: this is said after every read, and nearly always the same
        }

        IsConfirmed = !kept;
        Talk?.IsHeld = kept;
    }

    /// <summary>The issue's web page was found.</summary>
    /// <param name="page">The page.</param>
    internal void ShowIssue(Uri page)
    {
        _issuePage = page;
        ShowLinks();
    }

    /// <summary>Its live session was found, or it has none.</summary>
    /// <param name="session">The session.</param>
    /// <param name="namedBy">The name it was found under, or null for a linked one.</param>
    internal void ShowSession(WallTarget? session, string? namedBy = null)
    {
        (Session, NamedBy) = (session, namedBy);
        Tell(nameof(HasTerminal), nameof(HasActions), nameof(OpenLabel));
    }

    /// <summary>Needs You was read.</summary>
    /// <param name="row">Its row about this card, or null.</param>
    internal void ShowWaiting(string? row)
    {
        _waits = row;
        Asks();
    }

    private PhoneCommand Sheet(CardSheetKind kind) => new(() => _taps.Sheet(this, kind));

    private void Asks() => Tell(nameof(Question), nameof(IsInNeedsYou));

    // why: a move names the version of the card as it is shown when the finger lifts, so the buttons don't change with each version
    private IReadOnlyList<PhoneChoice> MovesOf(CardFacts facts) =>
        [.. facts.MoveTo.Select(c => new PhoneChoice(c, IsOn: false, new PhoneCommand(() => _taps.Move(this, c))))];

    private void ShowLinks()
    {
        var links = LinksOf();
        if (!links.SequenceEqual(Links))
        {
            Links = links;
            Tell(nameof(Links), nameof(HasActions));
        }
    }

    private void OpenNotes()
    {
        _notesOpen = true;
        Tell(nameof(NotesShown), nameof(HasMoreNotes));
    }

    // why: a search through long notes at every read costs, and links that read the same keep their buttons
    private void ShowNoteLinks(string? before)
    {
        if (string.Equals(Facts.Notes, before, StringComparison.Ordinal))
        {
            return;
        }

        var links = NoteLinksOf(Facts);
        if (!links.SequenceEqual(NoteLinks))
        {
            NoteLink.Forget();
            NoteLinks = links;
            Tell(nameof(NoteLinks));
        }
    }

    private static IReadOnlyList<CardLink> NoteLinksOf(CardFacts facts) => facts.Notes is { } notes ? TextLinks.LinksIn(notes, includeComputer: false) : [];

    private List<CardLink> LinksOf() =>
    [
        .. (_issuePage ?? CardRefs.GitHubIssue(Facts.Issue)) is { } issue ? (CardLink[])[new("Open issue", issue)] : [],
        .. Facts.PullRequest is { } pr ? (CardLink[])[new("Open pull request", pr)] : [],
    ];

    private void Tell(params ReadOnlySpan<string> names)
    {
        foreach (var name in names)
        {
            OnChanged(name);
        }
    }
}
