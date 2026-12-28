using Aw.Kernel.Json;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Api;

/// <summary>preferences.json's bytes and <see cref="UiPreferences"/> (UI spec §12.3), through the app's JSON context.</summary>
internal static class PreferencesJson
{
    /// <summary>Parses a preferences file.</summary>
    /// <param name="json">The file's bytes, or null when there is none.</param>
    /// <returns>The clamped preferences, or <see cref="UiPreferences.Defaults"/> when there is no file, or it is malformed or of another version.</returns>
    internal static UiPreferences Read(ReadOnlySpan<byte> json)
    {
        var file = AwJson.Deserialize<PreferencesFile>(json, SindriApiClient.Json);
        if (file.IsError || file.Value.Version != UiPreferences.CurrentVersion)
        {
            return UiPreferences.Defaults;
        }

        var f = file.Value;
        var d = UiPreferences.Defaults;
        return Look(Linear(new UiPreferences(
            f.Version,
            f.Window,
            f.SheetWidth ?? d.SheetWidth,
            f.LastPage ?? d.LastPage,
            f.SeenIds ?? [],
            f.PaletteHistory ?? [],
            f.TextScale ?? d.TextScale,
            f.ReduceMotion ?? d.ReduceMotion,
            f.SeenPages ?? d.SeenPages), f), f).Clamp();
    }

    private static UiPreferences Look(UiPreferences read, PreferencesFile f) => read with { Theme = f.Theme ?? UiPreferences.ThemeDark };

    // The Reviews queue's board pick, repo order, folds and hidden repos; the Work page's switch pick, the strip's marker and fold, Home's layout and Moving fold, the board hub's flag/pick, and the live Wall's rollback flag/mode.
    private static UiPreferences Linear(UiPreferences read, PreferencesFile f) =>
        read with
        {
            WorkView = f.WorkView ?? UiPreferences.SindriView,
            LinearSince = f.LinearSince,
            HomeLayout = f.HomeLayout ?? UiPreferences.HomePanels,
            LinearUpdatesCollapsed = f.LinearUpdatesCollapsed ?? false,
            BoardHubEnabled = f.BoardHubEnabled ?? true,
            WorkLayout = f.WorkLayout ?? UiPreferences.ListLayout,
            WallViewEnabled = f.WallViewEnabled ?? true,
            WallDisplayMode = f.WallDisplayMode ?? UiPreferences.WallModeGrid,
            ReviewsBoard = f.ReviewsBoard ?? UiPreferences.ReviewsNeeds,
            ReviewsRepoOrder = f.ReviewsRepoOrder,
            ReviewsFoldedRepos = f.ReviewsFoldedRepos,
            ReviewsHiddenRepos = f.ReviewsHiddenRepos,
            ReviewsViewed = f.ReviewsViewed,
            ReviewsSeenHeads = f.ReviewsSeenHeads,
            ReviewsChat = f.ReviewsChat,
            TourDone = f.TourDone ?? false,
            ReviewsFindings = f.ReviewsFindings,
            HomeMovingExpanded = f.HomeMovingExpanded ?? false,
        };

    /// <summary>The preferences as the file's bytes (UTF-8 JSON, camelCase), clamped first, so a file never holds a value out of range.</summary>
    /// <param name="preferences">The preferences.</param>
    /// <returns>The bytes.</returns>
    internal static byte[] Write(UiPreferences preferences)
    {
        var p = preferences.Clamp();
        return AwJson.Serialize(new PreferencesFile(p.Version, p.Window, p.SheetWidth, p.LastPage, p.SeenIds, p.PaletteHistory, p.TextScale, p.ReduceMotion, p.SeenPages, p.WorkView, p.LinearSince, p.HomeLayout, p.LinearUpdatesCollapsed, p.BoardHubEnabled, p.WorkLayout, p.WallViewEnabled, p.WallDisplayMode, p.ReviewsBoard, p.ReviewsRepoOrder, p.ReviewsFoldedRepos, p.ReviewsHiddenRepos, p.ReviewsViewed, p.ReviewsSeenHeads, p.ReviewsChat, p.TourDone, p.Theme, p.ReviewsFindings, p.HomeMovingExpanded), SindriApiClient.Json);
    }
}
