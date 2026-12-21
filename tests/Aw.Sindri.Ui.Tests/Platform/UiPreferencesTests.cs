using System.Globalization;
using System.Text;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.Tests.Platform;

/// <summary>UI spec §12.3: the preferences file's shape, its clamp on read and its reset when malformed.</summary>
[Lane(TestLane.Unit)]
public sealed class UiPreferencesTests
{
    [Fact]
    public void The_defaults_are_version_1_on_Home_at_scale_1_with_the_default_sheet()
    {
        var d = UiPreferences.Defaults;

        Assert.Equal((1, null, 520.0, "Home", 1.0, false), (d.Version, d.Window, d.SheetWidth, d.LastPage, d.TextScale, d.ReduceMotion));
        Assert.Empty(d.SeenIds);
        Assert.Empty(d.PaletteHistory);
    }

    [Fact]
    public void The_review_chat_width_and_custom_buttons_round_trip_through_the_file()
    {
        var chat = new ReviewChatPrefs(512, [new ReviewActionPref("Checkout", ReviewActionPref.Shell, "gh pr checkout {number}"), new ReviewActionPref("Triage", ReviewActionPref.Workflow, "triage-pr")]);

        var read = PreferencesJson.Read(PreferencesJson.Write(UiPreferences.Defaults with { ReviewsChat = chat }));

        Assert.Equal(512, read.ReviewsChat?.Width);
        Assert.Equal(["Checkout|shell|gh pr checkout {number}", "Triage|workflow|triage-pr"], read.ReviewsChat?.Actions?.Select(static a => $"{a.Label}|{a.Kind}|{a.Command}"), StringComparer.Ordinal);
    }

    [Fact]
    public void The_review_chat_width_is_clamped_and_a_button_without_words_or_a_known_kind_is_dropped()
    {
        var clamped = (UiPreferences.Defaults with { ReviewsChat = new ReviewChatPrefs(5000, [new ReviewActionPref(" ", "shell", "x"), new ReviewActionPref("Run", "other", "x"), new ReviewActionPref("Run", "shell", "x")]) }).Clamp();

        Assert.Equal(ReviewChatPrefs.MaxWidth, clamped.ReviewsChat?.Width);
        Assert.Equal(["Run"], clamped.ReviewsChat?.Actions?.Select(static a => a.Label), StringComparer.Ordinal);
        Assert.Equal(ReviewChatPrefs.DefaultWidth, PreferencesJson.Read(Encoding.UTF8.GetBytes("{\"version\":1}")).ReviewsChat?.Width ?? ReviewChatPrefs.DefaultWidth);
    }

    [Fact]
    public void Seen_suggested_pages_round_trip_through_the_file()
    {
        var seen = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal) { ["aw/concept:billing"] = ["surface:route/GET:/a", "surface:route/GET:/b"] };

        var read = PreferencesJson.Read(PreferencesJson.Write(UiPreferences.Defaults with { SeenPages = seen }));

        Assert.Equal(["surface:route/GET:/a", "surface:route/GET:/b"], read.SeenPages["aw/concept:billing"]);
    }

    [Fact]
    public void The_Reviews_queue_prefs_round_trip_through_the_file()
    {
        var kept = UiPreferences.Defaults with { ReviewsBoard = UiPreferences.ReviewsMine, ReviewsRepoOrder = ["b/two", "a/one"], ReviewsFoldedRepos = ["needs|a/one"], ReviewsHiddenRepos = ["c/three"] };

        var read = PreferencesJson.Read(PreferencesJson.Write(kept));

        Assert.Equal((UiPreferences.ReviewsMine, "b/two a/one", "needs|a/one", "c/three"), (read.ReviewsBoard, Line(read.ReviewsRepoOrder), Line(read.ReviewsFoldedRepos), Line(read.ReviewsHiddenRepos)));
    }

    [Fact]
    public void A_file_without_the_Reviews_prefs_reads_Needs_My_Review_and_no_order()
    {
        var read = PreferencesJson.Read("""{"version":1}"""u8);

        Assert.Equal((UiPreferences.ReviewsNeeds, string.Empty, string.Empty, string.Empty), (read.ReviewsBoard, Line(read.ReviewsRepoOrder), Line(read.ReviewsFoldedRepos), Line(read.ReviewsHiddenRepos)));
    }

    [Fact]
    public void The_Reviews_prefs_drop_blank_and_repeated_entries_and_an_unknown_board()
    {
        var clamped = (UiPreferences.Defaults with { ReviewsBoard = "elsewhere", ReviewsRepoOrder = ["a/one", " ", "a/one", "b/two"], ReviewsHiddenRepos = ["", "c/three", "c/three"] }).Clamp();

        Assert.Equal((UiPreferences.ReviewsNeeds, "a/one b/two", "c/three"), (clamped.ReviewsBoard, Line(clamped.ReviewsRepoOrder), Line(clamped.ReviewsHiddenRepos)));
    }

    [Fact]
    public void The_Viewed_files_and_the_opened_heads_round_trip_through_the_file()
    {
        var kept = UiPreferences.Defaults with
        {
            ReviewsViewed = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal) { ["acme/api#7"] = new Dictionary<string, string>(StringComparer.Ordinal) { ["src/A.cs"] = "f1" } },
            ReviewsSeenHeads = new Dictionary<string, string>(StringComparer.Ordinal) { ["acme/api#7"] = "abc123" },
        };

        var read = PreferencesJson.Read(PreferencesJson.Write(kept));

        Assert.Equal(("f1", "abc123"), (read.ReviewsViewed?["acme/api#7"]["src/A.cs"], read.ReviewsSeenHeads?["acme/api#7"]));
        Assert.Equal(kept, read);
    }

    [Fact]
    public void A_file_without_the_Viewed_prefs_reads_no_viewed_files_and_no_heads()
    {
        var read = PreferencesJson.Read("""{"version":1}"""u8);

        Assert.Equal((0, 0), (read.ReviewsViewed?.Count ?? 0, read.ReviewsSeenHeads?.Count ?? 0));
    }

    [Fact]
    public void The_Viewed_prefs_keep_the_newest_PRs_and_drop_blank_entries()
    {
        var viewed = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal) { [" "] = new Dictionary<string, string>(StringComparer.Ordinal) { ["a"] = "x" }, ["empty#1"] = new Dictionary<string, string>(StringComparer.Ordinal) };
        for (var i = 0; i < UiPreferences.MaxViewedPulls + 5; i++)
        {
            viewed["acme/api#" + i.ToString(CultureInfo.InvariantCulture)] = new Dictionary<string, string>(StringComparer.Ordinal) { ["a.cs"] = "f", [" "] = "g", ["b.cs"] = string.Empty };
        }

        var clamped = (UiPreferences.Defaults with { ReviewsViewed = viewed }).Clamp();

        Assert.Equal(UiPreferences.MaxViewedPulls, clamped.ReviewsViewed?.Count);
        Assert.False(clamped.ReviewsViewed?.ContainsKey("acme/api#0"));
        Assert.Equal(["a.cs"], clamped.ReviewsViewed?["acme/api#" + (UiPreferences.MaxViewedPulls + 4).ToString(CultureInfo.InvariantCulture)].Keys, StringComparer.Ordinal);
    }

    private static string Line(IReadOnlyList<string>? entries) => string.Join(' ', entries ?? []);

    [Fact]
    public void A_file_without_seen_pages_reads_them_as_empty()
    {
        var read = PreferencesJson.Read("""{"version":1,"lastPage":"Context"}"""u8);

        Assert.Equal("Context", read.LastPage);
        Assert.Empty(read.SeenPages);
    }

    [Fact]
    public void The_file_is_camel_case_json_with_a_version()
    {
        var json = Encoding.UTF8.GetString(PreferencesJson.Write(UiPreferences.Defaults with { Window = new WindowBounds(1, 2, 1000, 700), SeenIds = ["a"] }));

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        Assert.Equal(1, root.GetProperty("version").GetInt32());
        Assert.Equal(1000, root.GetProperty("window").GetProperty("width").GetDouble());
        Assert.Equal(520, root.GetProperty("sheetWidth").GetDouble());
        Assert.Equal("Home", root.GetProperty("lastPage").GetString());
        Assert.Equal("a", root.GetProperty("seenIds")[0].GetString());
        Assert.Equal(0, root.GetProperty("paletteHistory").GetArrayLength());
        Assert.Equal(1, root.GetProperty("textScale").GetDouble());
        Assert.False(root.GetProperty("reduceMotion").GetBoolean());
    }

    [Fact]
    public void A_file_round_trips()
    {
        var prefs = UiPreferences.Defaults with { Window = new WindowBounds(-10, 20, 1440, 900), SheetWidth = 700, LastPage = "Settings", SeenIds = ["r1", "r2"], PaletteHistory = ["Health"], TextScale = 0.9, ReduceMotion = true };

        Assert.Equal(prefs, PreferencesJson.Read(PreferencesJson.Write(prefs)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{ not json")]
    [InlineData("""{"version":"one"}""")]
    [InlineData("""{"version":0,"sheetWidth":600,"lastPage":"Work","seenIds":[],"paletteHistory":[],"textScale":1,"reduceMotion":false}""")]
    [InlineData("""{"version":2,"sheetWidth":600,"lastPage":"Work","seenIds":[],"paletteHistory":[],"textScale":1,"reduceMotion":false}""")]
    public void A_malformed_or_foreign_file_reads_as_the_defaults(string text) =>
        Assert.Equal(UiPreferences.Defaults, PreferencesJson.Read(Encoding.UTF8.GetBytes(text)));

    [Fact]
    public void Missing_lists_read_as_empty() =>
        Assert.Equal(
            UiPreferences.Defaults with { LastPage = "Work" },
            PreferencesJson.Read("""{"version":1,"sheetWidth":520,"lastPage":"Work","textScale":1,"reduceMotion":false}"""u8));

    [Theory]
    [InlineData(300, 200, 1000, 600)]
    [InlineData(999, 599, 1000, 600)]
    [InlineData(1280, 800, 1280, 800)]
    public void The_window_grows_to_the_minimum(double width, double height, double clampedWidth, double clampedHeight) =>
        Assert.Equal(new WindowBounds(5, 6, clampedWidth, clampedHeight), (UiPreferences.Defaults with { Window = new WindowBounds(5, 6, width, height) }).Clamp().Window);

    [Theory]
    [InlineData(double.NaN, 0, 1000, 700)]
    [InlineData(0, double.PositiveInfinity, 1000, 700)]
    [InlineData(0, 0, double.NaN, 700)]
    [InlineData(0, 0, 1000, double.NegativeInfinity)]
    public void Bounds_that_arent_finite_are_dropped(double x, double y, double width, double height) =>
        Assert.Null((UiPreferences.Defaults with { Window = new WindowBounds(x, y, width, height) }).Clamp().Window);

    [Theory]
    [InlineData(100, 420)]
    [InlineData(420, 420)]
    [InlineData(600, 600)]
    [InlineData(760, 760)]
    [InlineData(5000, 760)]
    [InlineData(double.NaN, 520)]
    public void The_sheet_width_is_clamped(double width, double clamped) =>
        Assert.Equal(clamped, (UiPreferences.Defaults with { SheetWidth = width }).Clamp().SheetWidth);

    [Theory]
    [InlineData(0.5, 0.9)]
    [InlineData(1.1, 1.1)]
    [InlineData(2, 1.3)]
    [InlineData(double.NaN, 1)]
    [InlineData(double.PositiveInfinity, 1)]
    public void The_text_scale_is_clamped(double scale, double clamped) =>
        Assert.Equal(clamped, (UiPreferences.Defaults with { TextScale = scale }).Clamp().TextScale);

    [Theory]
    [InlineData("Home", "Home")]
    [InlineData("Settings", "Settings")]
    [InlineData("queue", "Home")]
    [InlineData("Decisions", "Home")]
    [InlineData("Health", "Home")]
    [InlineData("", "Home")]
    public void An_unknown_page_reads_as_Home(string page, string clamped) =>
        Assert.Equal(clamped, (UiPreferences.Defaults with { LastPage = page }).Clamp().LastPage);

    [Fact]
    public void Four_thousand_seen_ids_are_all_kept()
    {
        var many = Enumerable.Range(0, 4000).Select(i => "r" + i.ToString(CultureInfo.InvariantCulture)).ToList();

        Assert.Equal(many, (UiPreferences.Defaults with { SeenIds = many }).Clamp().SeenIds);
    }

    [Fact]
    public void Seen_ids_drop_blanks_and_repeats_and_keep_the_newest()
    {
        var many = Enumerable.Range(0, UiPreferences.MaxSeenIds + 10).Select(i => "r" + i.ToString(CultureInfo.InvariantCulture)).ToList();

        var clamped = (UiPreferences.Defaults with { SeenIds = ["", " ", .. many, "r5"] }).Clamp().SeenIds;

        Assert.Equal(UiPreferences.MaxSeenIds, clamped.Count);
        Assert.Equal(("r" + (UiPreferences.MaxSeenIds + 9).ToString(CultureInfo.InvariantCulture), "r5"), (clamped[^2], clamped[^1]));   // a repeat keeps its newest place
        Assert.DoesNotContain("", clamped, StringComparer.Ordinal);
        Assert.Equal(clamped.Count, clamped.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Palette_history_keeps_the_newest_entries()
    {
        var many = Enumerable.Range(0, 30).Select(i => "cmd" + i.ToString(CultureInfo.InvariantCulture)).ToList();

        var clamped = (UiPreferences.Defaults with { PaletteHistory = many }).Clamp().PaletteHistory;

        Assert.Equal(many.TakeLast(UiPreferences.MaxPaletteHistory), clamped, StringComparer.Ordinal);
    }

    [Fact]
    public void Clamping_fixes_the_version() => Assert.Equal(1, (UiPreferences.Defaults with { Version = 7 }).Clamp().Version);
}
