using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): the Context map (F3 spec 1). Plain words for a person who has never read the spec; never a served sentence.</summary>
internal static partial class Labels
{
    /// <summary>The intent band's name.</summary>
    internal const string ContextMapBandIntent = "Why we're doing this";

    /// <summary>The product band's name.</summary>
    internal const string ContextMapBandProduct = "What it touches in the product";

    /// <summary>The code band's name.</summary>
    internal const string ContextMapBandCode = "What it touches in the code";

    /// <summary>The intent band's counts.</summary>
    /// <param name="tickets">How many tickets.</param>
    /// <param name="decisions">How many decisions.</param>
    /// <param name="conflicts">How many conflicts (left out at zero).</param>
    /// <returns>"1 ticket · 2 decisions · 1 conflict".</returns>
    internal static string ContextMapMetaIntent(int tickets, int decisions, int conflicts) => Dots(
        Count(tickets, "ticket", "tickets"),
        Count(decisions, "decision", "decisions"),
        conflicts > 0 ? Count(conflicts, "conflict", "conflicts") : null);

    /// <summary>The product band's counts.</summary>
    /// <param name="starts">How many features the read starts at.</param>
    /// <param name="knockOn">How many knock-on effects.</param>
    /// <param name="areas">How many areas in all.</param>
    /// <returns>"Starts at 1 feature · 2 knock-on effects · 9 areas in all".</returns>
    internal static string ContextMapMetaProduct(int starts, int knockOn, int areas) => Dots(
        "Starts at " + Count(starts, "feature", "features"),
        Count(knockOn, "knock-on effect", "knock-on effects"),
        string.Create(CultureInfo.InvariantCulture, $"{areas} {(areas == 1 ? "area" : "areas")} in all"));

    /// <summary>The code band's counts.</summary>
    /// <param name="files">How many files.</param>
    /// <param name="tests">How many of them are tests.</param>
    /// <param name="names">The function names' state as served: "ok", "stale", or any other (not indexed), the same reading as the coverage sentence (#4122).</param>
    /// <returns>"2 files · 0 tests · function names not indexed yet", "2 files · 0 tests · function names partly indexed" or "2 files · 0 tests".</returns>
    internal static string ContextMapMetaCode(int files, int tests, string names) => Dots(
        Count(files, "file", "files"),
        Count(tests, "test", "tests"),
        names switch
        {
            "ok" => null,
            "stale" => "function names partly indexed",
            _ => "function names not indexed yet",
        });

    /// <summary>The mark on a node the read starts at.</summary>
    internal const string ContextMapStartsHere = "Starts here";

    /// <summary>The footer of an anchor card.</summary>
    internal const string ContextMapInMap = "In the map";

    /// <summary>The footer's right side of an anchor card.</summary>
    internal const string ContextMapStartsHereFoot = "starts here";

    /// <summary>The footer of a decision in a conflict.</summary>
    internal const string ContextMapConflictFoot = "Conflict";

    /// <summary>The legend's confirmed line.</summary>
    internal const string ContextMapLegendConfirmed = "Confirmed";

    /// <summary>The legend's suggested line.</summary>
    internal const string ContextMapLegendSuggested = "Suggested by AI, not confirmed";

    /// <summary>The pill's words for a suggestion.</summary>
    /// <param name="percent">How sure the tool is, 0 to 100.</param>
    /// <returns>"suggested 74%".</returns>
    internal static string ContextMapSuggestedPct(int percent) => string.Create(CultureInfo.InvariantCulture, $"suggested {percent}%");

    /// <summary>The words on an edge's label pill.</summary>
    /// <param name="type">The served edge type.</param>
    /// <returns>The plain words, or the served type when this build does not know it.</returns>
    internal static string ContextMapEdgeWord(string type) => type switch
    {
        "decides" or "supersedes" => "decided by",
        "mentions" or "quotes" => "mentioned in",
        "conflicts" => "conflicts",
        "implements" => "implemented in",
        "tags" => "also tagged",
        "tests" => "tested by",
        "part-of" => "part of",
        "on" => "happens on",
        "reads" => "reads",
        "writes" => "writes",
        "depends-on" => "depends on",
        "step-of" => "step of",
        "moves-to" => "moves to",
        _ => type,
    };

    /// <summary>What a feature roll-up edge sums.</summary>
    /// <param name="type">The served edge type ('depends-on', 'reads' or 'writes').</param>
    /// <param name="count">The file pairs (imports) or files behind it.</param>
    /// <param name="example">The first cited pair or file, or null.</param>
    /// <returns>"3 imports, e.g. b1 -> o1", or "1 file, e.g. b1".</returns>
    internal static string ContextMapRollUp(string type, int count, string? example)
    {
        var unit = type == "depends-on" ? (count == 1 ? "import" : "imports") : (count == 1 ? "file" : "files");
        var sum = string.Create(CultureInfo.InvariantCulture, $"{count} {unit}");
        return example is null ? sum : sum + ", e.g. " + example;
    }

    /// <summary>The word for a node's kind.</summary>
    /// <param name="kind">The served kind, or "ticket", "decision" or "file".</param>
    /// <returns>The plain word, or the served kind when this build does not know it.</returns>
    internal static string ContextMapKindWord(string kind) => kind switch
    {
        "record" or "ticket" => "Ticket",
        "decision" => "Decision",
        "feature" => "Feature",
        "screen" => "Screen",
        "route" => "Route",
        "dialog" => "Dialog",
        "email" or "api" => "API",
        "action" => "Action",
        "data" => "Data",
        "code" or "file" => "File",
        "test" => "Test",
        _ => kind,
    };

    /// <summary>A node's name for assistive technology.</summary>
    /// <param name="kindWord">The kind word.</param>
    /// <param name="label">The node's label.</param>
    /// <returns>"Feature: Tab manager".</returns>
    internal static string ContextMapNodeName(string kindWord, string label) => kindWord + ": " + label;

    /// <summary>The mark on the page head of a draft map.</summary>
    internal const string ContextMapDraftTag = "Draft map";

    /// <summary>The map view's name in the view switch.</summary>
    internal const string ContextMapViewMap = "Map";

    /// <summary>The files view's name in the view switch.</summary>
    internal const string ContextMapViewFiles = "Files";

    /// <summary>The view switch's name for assistive technology.</summary>
    internal const string ContextMapViewName = "View";

    /// <summary>The caption detail of the node the read starts at.</summary>
    internal const string ContextMapAnchorDetail = "where this item starts";

    /// <summary>The coverage area for tickets and decisions.</summary>
    internal const string ContextMapAreaIntent = "Tickets and decisions";

    /// <summary>The coverage area for the product.</summary>
    internal const string ContextMapAreaProduct = "Product";

    /// <summary>The coverage area for the code.</summary>
    internal const string ContextMapAreaCode = "Code";

    /// <summary>The Files view's note on the function names when the code index is not built.</summary>
    internal const string ContextMapNamesDetail = "Function names aren't indexed yet: the code index isn't built.";

    /// <summary>The function names reason (the Files view note and the coverage sentence) while the code index is being built.</summary>
    internal const string ContextMapNamesBuilding = "Function names aren't indexed yet: the code index is still building.";

    /// <summary>The function names reason (the Files view note and the coverage sentence) when the code index is damaged.</summary>
    internal const string ContextMapNamesDamaged = "Function names aren't indexed: the code index is damaged and will be rebuilt.";

    /// <summary>The function names reason (the Files view note and the coverage sentence) when no code index is set up for the repo.</summary>
    internal const string ContextMapNamesNotConfigured = "Function names aren't indexed: no code index is set up for this repo.";

    /// <summary>The function names reason (the Files view note and the coverage sentence) when the files belong to more than one repo.</summary>
    internal const string ContextMapNamesSeveralRepos = "Function names aren't indexed: these files are in more than one repo.";

    /// <summary>The coverage sentence's words when the map holds no files at all, so there is nothing to search (#3863).</summary>
    internal const string ContextMapNamesNoFiles = "Function names aren't indexed: there are no files to search.";

    /// <summary>The function names reason (the Files view note and the coverage sentence) for a reason the page does not know.</summary>
    internal const string ContextMapNamesUnknown = "Function names aren't indexed right now.";

    /// <summary>The coverage sentence when no area was searched.</summary>
    internal const string ContextMapSearchedNothing = "Nothing searched.";

    /// <summary>The coverage sentence's reason when the function names are not indexed.</summary>
    internal const string ContextMapNamesNotIndexed = "Function names aren't indexed yet.";

    /// <summary>The coverage sentence's words when the code index is at another commit, so only some function names are indexed.</summary>
    internal const string ContextMapNamesStale = "Function names are only partly indexed.";

    /// <summary>The coverage sentence's last part after a function names note: where the code index's state and its fix are shown (#4122).</summary>
    internal const string ContextMapNamesNextStep = "See " + CodeIndexCard + " on the " + System + " page.";

    /// <summary>The coverage sentence's first part.</summary>
    /// <param name="full">The areas searched in full.</param>
    /// <param name="partly">The areas searched in part (with <paramref name="full"/>, at least one area).</param>
    /// <returns>"Searched Code.", "Searched part of Why." or "Searched all of Product and part of Why and Code.".</returns>
    internal static string ContextMapSearchedSentence(IReadOnlyList<string> full, IReadOnlyList<string> partly) => (full.Count, partly.Count) switch
    {
        (_, 0) => "Searched " + AreaList(full) + ".",
        (0, _) => "Searched part of " + AreaList(partly) + ".",
        _ => "Searched all of " + AreaList(full) + (full.Count > 1 ? "," : string.Empty) + " and part of " + AreaList(partly) + ".",
    };

    /// <summary>The coverage sentence's reason for areas with no records.</summary>
    /// <param name="areas">The areas with no records (at least one).</param>
    /// <returns>"No Why or Product records." or "No Why, Product or Code records.".</returns>
    internal static string ContextMapNoRecords(IReadOnlyList<string> areas) => "No " + OrList(areas) + " records.";

    private static string OrList(IReadOnlyList<string> areas) => areas.Count switch
    {
        1 => areas[0],
        _ => string.Join(", ", areas.Take(areas.Count - 1)) + " or " + areas[^1],
    };

    private static string AreaList(IReadOnlyList<string> areas) => areas.Count switch
    {
        1 => areas[0],
        _ => string.Join(", ", areas.Take(areas.Count - 1)) + " and " + areas[^1],
    };

    /// <summary>The zoom in button.</summary>
    internal const string ContextMapZoomIn = "Zoom in";

    /// <summary>The zoom out button.</summary>
    internal const string ContextMapZoomOut = "Zoom out";

    /// <summary>The button that fits the whole map on the stage.</summary>
    internal const string ContextMapZoomFit = "Fit the map";

    /// <summary>The zoom level.</summary>
    /// <param name="scale">The scale, 1 for 100%.</param>
    /// <returns>"91%".</returns>
    internal static string ContextMapZoomPct(double scale) => string.Create(CultureInfo.InvariantCulture, $"{Math.Round(scale * 100, MidpointRounding.AwayFromZero)}%");

    private static string Count(int n, string one, string many) => string.Create(CultureInfo.InvariantCulture, $"{n} {(n == 1 ? one : many)}");

    internal static string Dots(params string?[] parts) => string.Join(" · ", parts.Where(p => !string.IsNullOrEmpty(p)));
}
