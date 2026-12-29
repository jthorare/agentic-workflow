using System.ComponentModel;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.ViewModels.Agents;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.ViewModels.Controls;

namespace Aw.Sindri.Ui.ViewModels.Palette;

/// <summary>
/// One palette entry (UI spec §8): a catalog row (its control, and its status: "ready" or
/// "Copy: sindri …", "Copied" for 1.5 s after a copy) or a page to go to, each with its key.
/// </summary>
internal sealed partial class PaletteEntry : ObservableObject
{
    // Control properties that change what the entry shows.
    private static readonly string[] _shown =
    [
        nameof(ControlViewModel.CopyLabel), nameof(ControlViewModel.Phase), nameof(ControlViewModel.Outcome),
        nameof(ControlViewModel.ErrorCode), nameof(ControlViewModel.ErrorDetail), nameof(ControlViewModel.IsAnnouncingSending),
    ];

    private PaletteEntry(string id, string label, string key, bool enabled, ControlViewModel? control, PageId? page, string notRun = Labels.NotInApp)
    {
        (Id, Label, Key, Runs, Control, Page, NotRun) = (id, label, key, enabled, control, page, notRun);
        control?.PropertyChanged += OnControlChanged;
    }

    // What a sendable row that Enter skips says instead of "ready".
    private string NotRun { get; }

    // A row the app has no sender for but opens a form (or dialog) for: it is called ready all the same.
    private bool OpensForm { get; init; }

    /// <summary>Stops listening to its control (the palette rebuilt its entries; the control outlives them).</summary>
    internal void Detach() => Control?.PropertyChanged -= OnControlChanged;

    /// <summary>Its id: the catalog action id, or "go:" and the page.</summary>
    public string Id { get; }

    /// <summary>The row's automation id ("PaletteEntry.go:Queue"), one per entry.</summary>
    public string AutomationId => "PaletteEntry." + Id;

    /// <summary>Its label.</summary>
    public string Label { get; }

    /// <summary>Its key ("G Q", the catalog's shortcut), or empty.</summary>
    public string Key { get; }

    /// <summary>True when it shows a key.</summary>
    public bool HasKey => Key.Length > 0;

    /// <summary>A catalog row's status, or empty for a page.</summary>
    public string Status => Control switch
    {
        null => string.Empty,
        { IsSending: true } => Control.IsAnnouncingSending ? Labels.Sending : string.Empty,   // "Sending…" after 300 ms, as the control's own live region says it; silent before, never "ready"
        { IsAccepted: true } => Control.Outcome,
        { IsFailed: true } => Control.ErrorCode,
        { IsSendable: true } => Runs ? Labels.Ready : NotRun,   // a sendable row is called ready only when Enter does something with it
        _ when OpensForm => Runs ? Labels.Ready : NotRun,
        _ when !Runs => NotRun,   // a copy-only row Enter does nothing with (the item sheet's close actions) says where it lives
        { CopyLabel: Labels.Copied } => Labels.Copied,
        _ => Labels.CopyCli(Control.Cli),
    };

    /// <summary>True while its command is being sent (the spinner; the label stays).</summary>
    public bool IsSending => Control?.IsSending == true;

    /// <summary>True after Sindri refused or failed its command: the code is its status and the detail shows under it.</summary>
    public bool IsFailed => Control?.IsFailed == true;

    /// <summary>The refusal's detail as served, or empty.</summary>
    public string ErrorDetail => Control?.ErrorDetail ?? string.Empty;

    /// <summary>True when Enter does something with it at all, even while it sends.</summary>
    internal bool Runs { get; }

    /// <summary>True when it has a status.</summary>
    public bool HasStatus => Control is not null;

    /// <summary>Its accessible name: its label and its status (an accepted command's outcome alone).</summary>
    public string Name => IsFailed ? $"{Label}, {Status}: {ErrorDetail}"
        : Control is { IsAccepted: true } ? Status   // the outcome names the command already: "Rebuild views: done"
        : Status.Length > 0 ? Label + ", " + Status
        : HasDot ? WorkName
        : Spoken.Length > 0 ? Spoken
        : HasDetail ? Label + ", " + Detail
        : Label;

    /// <summary>True for a catalog row.</summary>
    public bool IsAction => Control is not null;

    /// <summary>True when Enter does something (not a command already sending).</summary>
    public bool IsEnabled => Runs && !IsSending;

    /// <summary>True while it is the palette's selection.</summary>
    public bool IsSelected { get; internal set => Set(ref field, value); }

    /// <summary>A catalog row's control, or null for a page.</summary>
    public ControlViewModel? Control { get; }

    /// <summary>For a Settings entry, the words that filter the Settings page to its setting; empty otherwise (#3362).</summary>
    public string SettingWords { get; private init; } = string.Empty;

    /// <summary>For the card offered when nothing is found, its title; null otherwise.</summary>
    internal string? NewCardTitle { get; private init; }

    /// <summary>A card entry's card, or null.</summary>
    internal BoardCardViewModel? Card { get; private init; }

    /// <summary>Where an agent's entry goes, or null.</summary>
    internal DeepLink? Link { get; private init; }

    /// <summary>A live session's entry: its name and program, with its repository and state under it.</summary>
    /// <param name="row">The session.</param>
    /// <returns>The entry.</returns>
    internal static PaletteEntry ForAgent(SessionRowView row) =>
        new("agent:" + row.Ref, BoardText.Clean(SessionPresentation.Title(row)), key: string.Empty, enabled: true, control: null, page: null)
        {
            Link = new DeepLink(DeepLinkKind.Session, row.Ref),
            Tag = BoardText.Clean(row.ProviderLabel),
            Detail = Line(BoardText.Clean(row.Repo), BoardText.Clean(SessionChips.Word(row.State))),
            Dot = SessionChips.For(row.State).Tone switch { "working" => PaletteDot.Running, "waiting" => PaletteDot.Waiting, _ => PaletteDot.Quiet },
            HeldBy = card => card.HasSession(row.Ref),
        };

    /// <summary>A board card's entry, under its issue's number, else its pull request's.</summary>
    /// <param name="card">The card.</param>
    /// <param name="board">The board's name, or null.</param>
    /// <returns>The entry.</returns>
    internal static PaletteEntry ForCard(BoardCardViewModel card, string? board = null)
    {
        var tag = TagOf(card);
        var label = CardLabel(card);
        var (dot, state) = StateOf(card);
        return new("card:" + card.Id, label, key: string.Empty, enabled: true, control: null, page: null)
        {
            Card = card,
            Title = card.DisplayTitle,
            Tag = tag,
            Detail = Line(board, state),
            Dot = dot,
            HeldBy = other => string.Equals(other.Id, card.Id, StringComparison.Ordinal),
        };
    }

    private static string TagOf(BoardCardViewModel card) => card.HasIssue ? card.DisplayIssueTag : card.PrNumberText;

    /// <summary>A card row's label: its number or key, then its title.</summary>
    /// <param name="card">The card.</param>
    /// <returns>The label.</returns>
    internal static string CardLabel(BoardCardViewModel card) => TagOf(card) is { Length: > 0 } tag ? tag + " " + card.DisplayTitle : card.DisplayTitle;

    /// <summary>A page entry's page, or null.</summary>
    public PageId? Page { get; }

    /// <summary>A catalog row's entry: it runs when wired, or for Stop Sindri (which goes to Health), and copies when the app has no form for it.</summary>
    /// <param name="control">The row's control.</param>
    /// <param name="runs">True when Enter does something with it.</param>
    /// <param name="notRun">What a sendable row that Enter skips says instead of "ready".</param>
    /// <param name="opensForm">True when the row opens a form or dialog of the app.</param>
    /// <returns>The entry.</returns>
    internal static PaletteEntry For(ControlViewModel control, bool runs, string notRun = Labels.NotInApp, bool opensForm = false) =>
        new(control.Action, control.Label, control.Shortcut, runs, control, page: null, notRun) { OpensForm = opensForm };

    /// <summary>The id of the Todo entry (Home with focus on the Todo panel).</summary>
    internal const string TodoId = "go:todo";

    /// <summary>The Todo entry: Home with focus on the Todo panel.</summary>
    /// <param name="key">Its key.</param>
    /// <param name="runs">True when the shell can do it.</param>
    /// <returns>The entry.</returns>
    internal static PaletteEntry ForTodo(string key, bool runs) => new(TodoId, Labels.TodoTitle, key, runs, control: null, page: null);

    /// <summary>The id of the New todo entry.</summary>
    internal const string NewTodoId = "NewTodo";

    /// <summary>The id of the first-run tour entry (#6111).</summary>
    internal const string StartTourId = "StartTour";

    /// <summary>The first-run tour entry: opens or replays the five-step tour.</summary>
    /// <returns>The entry.</returns>
    internal static PaletteEntry StartTour() => new(StartTourId, Labels.TourPaletteLabel, key: string.Empty, enabled: true, control: null, page: null);

    /// <summary>The New todo entry: it opens the quick-add box.</summary>
    /// <param name="key">Its key.</param>
    /// <returns>The entry.</returns>
    internal static PaletteEntry NewTodo(string key) => new(NewTodoId, Labels.QuickAddName, key, enabled: true, control: null, page: null);

    /// <summary>A Settings entry, listed under the palette's "Settings" heading ("Text size"): it shows Settings filtered to its words.</summary>
    /// <param name="id">The setting's id ("TextSize").</param>
    /// <param name="label">Its name ("Text size").</param>
    /// <param name="words">The filter words that show only its section.</param>
    /// <returns>The entry.</returns>
    internal static PaletteEntry ForSetting(string id, string label, string words) => new("setting:" + id, label, key: string.Empty, enabled: true, control: null, page: null) { SettingWords = words };

    /// <summary>A page's entry.</summary>
    /// <param name="page">The page.</param>
    /// <param name="key">Its key.</param>
    /// <returns>The entry.</returns>
    internal static PaletteEntry For(PageId page, string key) => new("go:" + page, Labels.Page(page), key, enabled: true, control: null, page);

    /// <summary>True when every character of <paramref name="query"/> appears in order in its label or its id (§8's fuzzy match).</summary>
    /// <param name="query">The query, lower case, without spaces.</param>
    /// <returns>True when it matches.</returns>
    internal bool Matches(string query) => query.Length == 0 || Subsequence(query, Label) || Subsequence(query, Id);

    /// <summary>
    /// How well <paramref name="query"/> matches its label, best first: the whole label or its card's number (0), its start (1), the start of a word in it (2),
    /// inside a word (3), then the scattered subsequence (4); a page ranks before an action at the same grade.
    /// </summary>
    /// <param name="query">The query, lower case, without spaces; not empty.</param>
    /// <returns>The rank.</returns>
    internal int Rank(string query) => (Grade(Label, Card, query) * 2) + (Page is null ? 1 : 0);

    /// <summary>The grade of <see cref="Rank"/>, for a label no row was made for yet.</summary>
    /// <param name="text">The label.</param>
    /// <param name="card">Its card, or null.</param>
    /// <param name="query">The query, lower case, without spaces; not empty.</param>
    /// <returns>0 to 4.</returns>
    internal static int Grade(string text, BoardCardViewModel? card, string query)
    {
        var label = text.ToLowerInvariant();
        var squeezed = label.Replace(" ", string.Empty, StringComparison.Ordinal);
        return squeezed == query || IsNumbered(card, query) ? 0
            : squeezed.StartsWith(query, StringComparison.Ordinal) ? 1
            : label.StartsWith(query, StringComparison.Ordinal) || label.Contains(" " + query, StringComparison.Ordinal) ? 2
            : squeezed.Contains(query, StringComparison.Ordinal) ? 3
            : 4;
    }

    // True when the query is its card's issue or pull request number typed whole, with or without "#": "43" is #43 and not #143.
    private static bool IsNumbered(BoardCardViewModel? card, string query)
    {
        return card is not null && (Is(card.IssueKey) || Is(card.DisplayIssueTag) || Is(card.PrNumberText));

        bool Is(string tag) => tag.Length > 0 && tag.TrimStart('#').Equals(query.TrimStart('#'), StringComparison.OrdinalIgnoreCase);
    }

    private static bool Subsequence(string query, string text)
    {
        var at = 0;
        foreach (var c in text)
        {
            if (at < query.Length && char.ToLowerInvariant(c) == query[at])
            {
                at++;
            }
        }

        return at == query.Length;
    }

    private void OnControlChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_shown.Contains(e.PropertyName, StringComparer.Ordinal))
        {
            OnChanged(nameof(Status));
            OnChanged(nameof(Name));
            OnChanged(nameof(IsSending));
            OnChanged(nameof(IsFailed));
            OnChanged(nameof(ErrorDetail));
            OnChanged(nameof(IsEnabled));
        }
    }
}
