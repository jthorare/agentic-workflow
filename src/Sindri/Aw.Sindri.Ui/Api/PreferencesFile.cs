using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Api;

/// <summary>
/// preferences.json as written (UI spec §12.3): <see cref="UiPreferences"/> with every field but the version optional, so
/// a file from an older build of the same version, or one edited by hand, keeps what it has and takes defaults for the rest.
/// </summary>
/// <param name="Version">The format.</param>
/// <param name="Window">The window's bounds.</param>
/// <param name="SheetWidth">The sheet's width.</param>
/// <param name="LastPage">The last page.</param>
/// <param name="SeenIds">Seen needs-you row ids.</param>
/// <param name="PaletteHistory">Palette entries run.</param>
/// <param name="TextScale">The text scale.</param>
/// <param name="ReduceMotion">The in-app Reduce motion switch.</param>
/// <param name="SeenPages">Seen suggested page keys per concept.</param>
/// <param name="WorkView">The Work page's last switch pick.</param>
/// <param name="LinearSince">The strip's dismissed marker.</param>
/// <param name="HomeLayout">What Home shows: panels or rows.</param>
/// <param name="LinearUpdatesCollapsed">True when the Linear updates panel is folded.</param>
/// <param name="BoardHubEnabled">The Work page's Board | List switcher; false turns it off.</param>
/// <param name="WorkLayout">The Work page's last pick on the Board | List | Wall switcher.</param>
/// <param name="WallViewEnabled">The Work page's Wall segment; false hides it and disables G L.</param>
/// <param name="WallDisplayMode">The Live Wall layout mode: grid or columns.</param>
/// <param name="ReviewsBoard">The Reviews sidebar entry last picked: needs or mine.</param>
/// <param name="ReviewsRepoOrder">The Reviews queue's repo order.</param>
/// <param name="ReviewsFoldedRepos">The Reviews queue's folded repo headings.</param>
/// <param name="ReviewsHiddenRepos">The Reviews queue's hidden repos.</param>
/// <param name="ReviewsViewed">The files marked Viewed per PR, with their fingerprints.</param>
/// <param name="ReviewsSeenHeads">The head each PR had when the viewer last opened it.</param>
/// <param name="ReviewsChat">The review chat pane's width and the custom review buttons.</param>
/// <param name="TourDone">True once the first-run tour was completed or skipped.</param>
/// <param name="Theme">The colour theme: dark, light or system (#6112).</param>
/// <param name="ReviewsFindings">The review findings dismissed or posted, per pull request.</param>
/// <param name="ReviewsDrafts">The reviews not sent yet.</param>
internal sealed record PreferencesFile(
    int Version,
    WindowBounds? Window = null,
    double? SheetWidth = null,
    string? LastPage = null,
    IReadOnlyList<string>? SeenIds = null,
    IReadOnlyList<string>? PaletteHistory = null,
    double? TextScale = null,
    bool? ReduceMotion = null,
    IReadOnlyDictionary<string, IReadOnlyList<string>>? SeenPages = null,
    string? WorkView = null,
    string? LinearSince = null,
    string? HomeLayout = null,
    bool? LinearUpdatesCollapsed = null,
    bool? BoardHubEnabled = null,
    string? WorkLayout = null,
    bool? WallViewEnabled = null,
    string? WallDisplayMode = null,
    string? ReviewsBoard = null,
    IReadOnlyList<string>? ReviewsRepoOrder = null,
    IReadOnlyList<string>? ReviewsFoldedRepos = null,
    IReadOnlyList<string>? ReviewsHiddenRepos = null,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? ReviewsViewed = null,
    IReadOnlyDictionary<string, string>? ReviewsSeenHeads = null,
    ReviewChatPrefs? ReviewsChat = null,
    bool? TourDone = null,
    string? Theme = null,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? ReviewsFindings = null,
    IReadOnlyDictionary<string, ReviewDraftPrefs>? ReviewsDrafts = null);
