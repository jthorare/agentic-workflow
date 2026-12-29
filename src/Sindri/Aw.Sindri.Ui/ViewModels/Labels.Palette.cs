namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): the command palette and the shortcuts sheet (§8, §12.4).</summary>
internal static partial class Labels
{
    /// <summary>The ⌘K field's key chip on macOS.</summary>
    internal const string SearchKey = "⌘K";

    /// <summary>The key chip where the command key is Ctrl (Linux, Windows).</summary>
    internal const string SearchKeyCtrl = "Ctrl+K";

    /// <summary>The key chip's words before its letter where there is no Command icon.</summary>
    internal const string SearchKeyModifier = "Ctrl+";

    /// <summary>The ⌘K chip's letter, drawn after the ⌘ icon.</summary>
    internal const string SearchKeyLetter = "K";

    /// <summary>The palette's accessible name.</summary>
    internal const string Palette = "Command palette";

    /// <summary>The palette's section of catalog actions.</summary>
    internal const string PaletteActions = "Actions";
    internal const string PaletteAddHeading = "Add";

    /// <summary>The palette's section of pages.</summary>
    internal const string PaletteGoTo = "Go to";

    /// <summary>The palette section of the board's cards.</summary>
    internal const string PaletteCards = "Cards";

    /// <summary>The palette's section of pull requests.</summary>
    internal const string PalettePulls = "Pull requests";

    /// <summary>The palette's section of issues.</summary>
    internal const string PaletteIssues = "Issues";

    /// <summary>The palette's section of live agents.</summary>
    internal const string PaletteAgents = "Agents";

    /// <summary>The palette section of Settings entries.</summary>
    internal const string PaletteSettings = "Settings";

    /// <summary>A card's state on its palette row: a failed one.</summary>
    internal const string PaletteStateFailed = "failed";

    /// <summary>A card that waits.</summary>
    internal const string PaletteStateWaiting = "waiting";

    /// <summary>A card at work.</summary>
    internal const string PaletteStateRunning = "running";

    /// <summary>A found pull request's state: the search holds open ones only.</summary>
    internal const string PalettePullOpen = "open";

    /// <summary>The Enter key's cap.</summary>
    internal const string PaletteEnterKey = "Enter";

    /// <summary>What Enter does.</summary>
    internal const string PaletteEnterDoes = "opens";

    /// <summary>The chord's cap.</summary>
    internal const string PaletteBoardKey = "Ctrl+Enter";

    /// <summary>What the chord does.</summary>
    internal const string PaletteBoardDoes = "shows it on the board";

    /// <summary>The Escape key's cap.</summary>
    internal const string PaletteEscKey = "Esc";

    /// <summary>What Escape does.</summary>
    internal const string PaletteEscDoes = "closes";

    /// <summary>The three keys as one line, for a screen reader.</summary>
    internal const string PaletteKeys = PaletteEnterKey + " " + PaletteEnterDoes + ", " + PaletteBoardKey + " " + PaletteBoardDoes + ", " + PaletteEscKey + " " + PaletteEscDoes;

    /// <summary>What Ctrl+Enter says of a row that no card of the board holds.</summary>
    internal const string PaletteNotOnBoard = "No card on this board holds it";

    /// <summary>What Ctrl+Enter says before any board was read.</summary>
    internal const string PaletteNoBoard = "The board isn't loaded yet. Open the board (G B), then try again";

    /// <summary>What it says when several cards hold the row and none stands out.</summary>
    internal const string PaletteManyCards = "More than one card on this board holds it";

    /// <summary>The query field's words while it is empty.</summary>
    internal const string PalettePlaceholder = "Search, or paste a link";

    /// <summary>The heading over the card offered when nothing is found.</summary>
    internal const string PaletteNothingNamed = "Nothing has this name.";

    /// <summary>A pull request whose checks passed.</summary>
    internal const string PaletteTestsPassed = "tests passed";

    /// <summary>One whose checks failed.</summary>
    internal const string PaletteTestsFailed = "tests failed";

    /// <summary>One whose checks run.</summary>
    internal const string PaletteTestsRunning = "tests running";

    /// <summary>The agents' heading while nothing is typed.</summary>
    internal const string PaletteAgentsAtWork = "Agents at work";

    /// <summary>The agents' group when they could not be read.</summary>
    internal const string PaletteAgentsUnread = "The agents couldn't be read, so they are missing here.";

    /// <summary>The agents' group while they are read and no row shows.</summary>
    internal const string PaletteAgentsAwaited = "Still looking through the agents";

    /// <summary>The pull requests' group when they could not be read.</summary>
    internal const string PalettePullsUnread = "The pull requests couldn't be read, so they are missing here.";

    /// <summary>The issues' group when they could not be read. The search reads what Sindri keeps, so it does not blame the tracker.</summary>
    internal const string PaletteIssuesUnread = "The issues couldn't be read, so they are missing here.";

    /// <summary>The button when nothing has the typed name.</summary>
    internal const string PaletteAddWithTitle = "Add a card with this title";

    /// <summary>A card's step on an agent's row.</summary>
    /// <param name="step">The step.</param>
    /// <param name="steps">Of how many.</param>
    /// <returns>The words.</returns>
    internal static string PaletteStep(int step, int steps) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"step {step} of {steps}");

    /// <summary>The offer under found rows.</summary>
    /// <param name="title">The typed words.</param>
    /// <returns>The words.</returns>
    internal static string PaletteAddNamed(string title) => "Add a card \"" + title + "\"";

    /// <summary>Said of an offer while no row is selected.</summary>
    internal const string PaletteEnterWaits = "Enter does nothing until a row is chosen with the arrows";

    /// <summary>Said of an offer while another row is selected.</summary>
    internal const string PaletteNotSelected = "Not selected";

    /// <summary>The offer of a card for a typed issue.</summary>
    /// <param name="issue">The issue as 'owner/name#number'.</param>
    /// <returns>The words.</returns>
    internal static string PaletteAddIssue(string issue) => "Add a card for " + issue;

    /// <summary>Where that card would go.</summary>
    /// <param name="board">The board's name.</param>
    /// <returns>The words.</returns>
    internal static string PaletteOnBoard(string board) => "On the board " + board;

    /// <summary>What a screen reader says of the button.</summary>
    /// <param name="board">The board's name.</param>
    /// <param name="title">The typed words.</param>
    /// <returns>The words.</returns>
    internal static string PaletteAddSpoken(string board, string title) => PaletteAddWithTitle + ": " + title + ", on the board " + board;

    /// <summary>A ready entry's status.</summary>
    internal const string Ready = "ready";

    /// <summary>A ready row the app has no sender for: shown, never run (K8).</summary>
    internal const string NotInApp = "coming soon";

    /// <summary>A ready item action that lives on the item's sheet (it needs the version the sheet shows): shown, never run from the palette.</summary>
    internal const string OnItemSheet = "on the item's sheet";

    /// <summary>The palette's line when nothing matches.</summary>
    internal const string NoMatches = "Nothing matches";

    /// <summary>The palette's line for a text Sindri does not take: nothing was searched.</summary>
    internal const string PaletteTooLong = "Too long to search: 500 characters at most";

    /// <summary>The views banner's live text while the views rebuild (the sentence on screen carries a moving cursor).</summary>
    internal const string ViewsRebuilding = "Refreshing the lists";

    /// <summary>The live text when the stalled or rebuilding banner goes away.</summary>
    internal const string ViewsRecovered = "Lists are up to date";

    /// <summary>The shortcuts sheet's title and accessible name.</summary>
    internal const string Shortcuts = "Keyboard shortcuts";

    /// <summary>The shortcuts sheet's closing hint.</summary>
    internal const string EscCloses = "Esc closes";

    /// <summary>The offer when nothing is found.</summary>
    /// <param name="board">The board's name.</param>
    /// <param name="title">The typed words.</param>
    /// <returns>The words.</returns>
    internal static string PaletteNewCard(string board, string title) => "Add a card to " + board + ": " + title;

    /// <summary>What a form with a draft in it says of a card the palette could not add.</summary>
    /// <param name="title">The title that was sent.</param>
    /// <param name="reason">Why it was not added.</param>
    /// <returns>The words.</returns>
    internal static string PaletteCardNotAdded(string title, string reason) => "Not added: \"" + title + "\". " + reason;

    /// <summary>What it says of a card that was added but whose notes were not.</summary>
    /// <param name="title">The card's title.</param>
    /// <param name="reason">Why the notes are missing.</param>
    /// <returns>The words.</returns>
    internal static string PaletteCardAddedWithoutNotes(string title, string reason) => "Added \"" + title + "\". " + reason;

    /// <summary>A cli-only entry's status: "Copy: sindri doctor".</summary>
    /// <param name="cli">The catalog's CLI.</param>
    /// <returns>The words.</returns>
    internal static string CopyCli(string cli) => "Copy: " + cli;

    /// <summary>§8's fixed keys and what they do, in the table's order (the `?` sheet).</summary>
    internal static IReadOnlyList<(string Keys, string Action)> FixedKeys { get; } =
    [
        ("⌘K / Ctrl+K", Palette),
        ("G then H N D T P Q B L C A . S V J O M W R U", "Go to a page: H or N Home, D Decisions on Home, T Todo on Home, P Projects, Q Work, B Work on the board, L Work on the live wall, C Context, A Agents, . or S System, V Reviews, J Jobs, O Connections, M Memory, W Workflows, R Resources, U Settings"),
        ("V", "On Work: switch between Board and List"),
        ("J / K", "Next / previous row"),
        ("Enter / Esc", "Open the details panel / close the top layer"),
        ("O", "Open the linked page"),
        ("A", "The row's primary action"),
        ("Shift+A", MarkAllSeen),
        ("X", "Decline"),
        ("Y", "Copy the row's command"),
        ("C / ⌘N / Ctrl+N", "New item"),
        ("/", "Filter this list"),
        ("?", "Shortcuts sheet"),
        ("⌘, / Ctrl+,", Settings),
        ("N", "New todo"),
        ("⌘⇧N / Ctrl+Shift+N", "New todo from anywhere"),
        ("⌘⇧M / Ctrl+Shift+M", "Open or close the Centralized Mate"),
        ("⌘Z / Ctrl+Z", "Undo the last action"),
        ("F6 / Shift+F6", "Next / previous area"),
        .. TodoPanelKeys,
    ];
}
