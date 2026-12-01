using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): the Context page's whole map (whole-map spec §3).</summary>
internal static partial class Labels
{
    /// <summary>The head over the whole map.</summary>
    /// <param name="version">The map version ('v3').</param>
    /// <returns>"Context · the whole map · v3".</returns>
    internal static string ContextWholeHead(string version) => "Context · the whole map · " + version;

    /// <summary>The last step of the map's breadcrumb while a query's answer is on it.</summary>
    internal const string ContextCrumbAnswer = "Starting points";

    /// <summary>The map breadcrumb's accessible name.</summary>
    internal const string ContextMapCrumbsName = "Where you are on the map";

    /// <summary>The paging line over an open area's list.</summary>
    /// <param name="page">The page on screen.</param>
    /// <param name="pages">How many pages there are.</param>
    /// <param name="shown">How many items the page holds.</param>
    /// <param name="total">How many the area holds.</param>
    /// <returns>"Page 2 of 3 · 50 of 121 items".</returns>
    internal static string ContextWholeAreaPage(int page, int pages, int shown, int total) =>
        string.Create(CultureInfo.InvariantCulture, $"Page {page} of {pages} · {shown} of {total} items");

    /// <summary>The button to the previous page of an open area.</summary>
    internal const string ContextWholePreviousPage = "Previous page";

    /// <summary>The button to the next page of an open area.</summary>
    internal const string ContextWholeNextPage = "Next page";

    /// <summary>The accessible name of an open area's ranked list.</summary>
    internal const string ContextWholeAreaList = "Items of this feature, most linked first";

    /// <summary>The counts on an area tile of the whole-repo overview.</summary>
    /// <param name="code">How many code files.</param>
    /// <param name="features">How many features.</param>
    /// <param name="records">How many records and decisions.</param>
    /// <returns>"1980 code files · 71 features · 96 records".</returns>
    internal static string ContextWholeTileCounts(int code, int features, int records) => string.Create(
        CultureInfo.InvariantCulture,
        $"{code} {(code == 1 ? "code file" : "code files")} · {features} {(features == 1 ? "feature" : "features")} · {records} {(records == 1 ? "record" : "records")}");

    /// <summary>The accessible name of one area tile of the overview.</summary>
    /// <param name="label">The area's name.</param>
    /// <param name="counts">The tile's counts line.</param>
    /// <returns>"Billing, 12 code files · 2 features · 1 record. Press Enter to open."</returns>
    internal static string ContextWholeAreaCardName(string label, string counts) => $"{label}, {counts}. Press Enter to open.";

    /// <summary>The line over the overview's tiles.</summary>
    /// <param name="areas">How many areas.</param>
    /// <param name="items">How many items they hold in all.</param>
    /// <returns>"57 areas · 12171 items".</returns>
    internal static string ContextWholeTilesHead(int areas, int items) => string.Create(CultureInfo.InvariantCulture, $"{areas} {(areas == 1 ? "area" : "areas")} · {items} {(items == 1 ? "item" : "items")}");

    /// <summary>The accessible name of the overview's tiles.</summary>
    internal const string ContextWholeTilesName = "Areas of the repo, largest first";

    /// <summary>The accessible name of the skeleton rows while a list is read.</summary>
    internal const string ContextWholeListLoading = "Reading the list…";

    /// <summary>The line when a list could not be read.</summary>
    internal const string ContextWholeListFailed = "Couldn't read this list";

    /// <summary>The accessible name of an opened concept's list.</summary>
    internal const string ContextWholeConceptList = "Files, features and records of this concept, most linked first";

    /// <summary>The accessible name of the row of tabs over a concept's list.</summary>
    internal const string ContextWholeConceptTabs = "Kinds in this concept";

    /// <summary>The line when a concept holds nothing.</summary>
    internal const string ContextWholeConceptEmpty = "No files in this concept yet.";

    /// <summary>One tab over a concept's list.</summary>
    /// <param name="tab">all, code, feature, record or pages.</param>
    /// <param name="count">How many items the tab holds.</param>
    /// <returns>"Code 1980", "Pages 3".</returns>
    internal static string ContextWholeConceptTab(string tab, int count)
    {
        var name = tab switch { "code" => "Code", "feature" => "Features", "record" => "Records", "pages" => "Pages", _ => "All" };
        return string.Create(CultureInfo.InvariantCulture, $"{name} {count}");
    }

    /// <summary>The name of an opened concept's Map tab (#4830): no count, the cut line over the canvas carries the numbers.</summary>
    internal const string ContextWholeConceptMapTab = "Map";

    /// <summary>The accessible name of the cut map's canvas.</summary>
    internal const string ContextWholeConceptMapName = "The most linked nodes of this concept and the links among them";

    /// <summary>The line while the Map tab's map is read.</summary>
    internal const string ContextWholeConceptMapLoading = "Drawing the map…";

    /// <summary>The line when the Map tab's map could not be read.</summary>
    internal const string ContextWholeConceptMapFailed = "Couldn't read the map";

    /// <summary>The line when the server has no node to draw for the concept.</summary>
    internal const string ContextWholeConceptMapEmpty = "Nothing to draw for this concept yet.";

    /// <summary>The line over the Map tab's canvas: what was cut. Nothing cut reads "12 nodes".</summary>
    /// <param name="nodes">The nodes drawn, and the concept's nodes before the cut.</param>
    /// <param name="links">The links drawn, and the concept's links before the cut.</param>
    /// <returns>"Top 40 of 2,147 nodes · 31 of 612 links, most linked first".</returns>
    internal static string ContextWholeConceptMapCut((int Shown, int All) nodes, (int Shown, int All) links)
    {
        if (nodes.Shown >= nodes.All)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{nodes.All:N0} {(nodes.All == 1 ? "node" : "nodes")}");
        }

        return string.Create(CultureInfo.InvariantCulture, $"Top {nodes.Shown:N0} of {nodes.All:N0} nodes · {links.Shown:N0} of {links.All:N0} links, most linked first");
    }

    /// <summary>The note when the nodes drawn on the Map tab have no link among them.</summary>
    /// <param name="cap">How many nodes the cut keeps.</param>
    /// <returns>"These nodes have no links among them in the top 40."</returns>
    internal static string ContextWholeConceptMapNoLinks(int cap) => string.Create(CultureInfo.InvariantCulture, $"These nodes have no links among them in the top {cap}.");

    /// <summary>The note by the search box when nothing on the map matches.</summary>
    internal const string ContextSearchNoMatches = "No matches";

    /// <summary>The button that empties the search box and returns to the full map.</summary>
    internal const string ContextSearchClear = "Clear search";

    /// <summary>The line when what was asked is not on the whole map.</summary>
    internal const string ContextWholeNoMatch = "None of those items are on the map.";

    /// <summary>The chip when more features were touched than were opened.</summary>
    /// <param name="more">How many features were not opened.</param>
    /// <returns>"2 more features touched".</returns>
    internal static string ContextWholeMoreTouched(int more) => string.Create(CultureInfo.InvariantCulture, $"{more} more {(more == 1 ? "feature" : "features")} touched");

    /// <summary>The clause on a band's label for what stays a tile and is not drawn as nodes.</summary>
    /// <param name="more">How many items the tiles hold in that band.</param>
    /// <param name="where">The feature, or "3 features".</param>
    /// <returns>"168 more in Billing".</returns>
    internal static string ContextWholeBandMore(int more, string where) => string.Create(CultureInfo.InvariantCulture, $"{more} more in {where}");

    /// <summary>The line over the stage while the map is read.</summary>
    internal const string ContextWholeLoading = "Reading the map…";

    /// <summary>The line when the open-time read failed.</summary>
    internal const string ContextWholeFailed = "Couldn't read the map";

    /// <summary>The failure line when the read passed the app's deadline (#4363): a timeout, not an unreachable service.</summary>
    internal const string ContextWholeTimedOut = "The map read timed out";

    /// <summary>The button that reads the map again.</summary>
    internal const string ContextWholeRetry = "Retry";

    /// <summary>The size of the map and when it was built.</summary>
    /// <param name="items">Nodes.</param>
    /// <param name="links">Edges.</param>
    /// <param name="builtAt">When it was built, in local time.</param>
    /// <returns>"412 items · 655 links · built 23 Oct 2026 06:00".</returns>
    internal static string ContextWholeSize(int items, int links, DateTimeOffset builtAt) =>
        string.Create(CultureInfo.InvariantCulture, $"{items} items · {links} links · built {builtAt:d MMM yyyy HH:mm}");

    /// <summary>The size line while a search or a zoom on an answer filters the map (issue 4306): what is drawn of the whole map.</summary>
    /// <param name="items">The items drawn, and the map's items.</param>
    /// <param name="links">The links drawn, and the map's links.</param>
    /// <param name="builtAt">When the map was built, in local time.</param>
    /// <returns>"13 of 412 items · 12 of 655 links · built 23 Oct 2026 06:00".</returns>
    internal static string ContextWholeSizeFiltered((int Shown, int All) items, (int Shown, int All) links, DateTimeOffset builtAt) =>
        string.Create(CultureInfo.InvariantCulture, $"{items.Shown} of {items.All} items · {links.Shown} of {links.All} links · built {builtAt:d MMM yyyy HH:mm}");

    /// <summary>A tile's count.</summary>
    /// <param name="members">How many items.</param>
    /// <returns>"34 items".</returns>
    internal static string ContextWholeMembers(int members) => string.Create(CultureInfo.InvariantCulture, $"{members} {(members == 1 ? "item" : "items")}");

    /// <summary>A tile's accessible name.</summary>
    /// <param name="label">The feature's label.</param>
    /// <param name="members">How many items.</param>
    /// <returns>"Billing, 34 items. Press Enter to open."</returns>
    internal static string ContextWholeTileName(string label, int members) => $"{label}, {ContextWholeMembers(members)}. Press Enter to open.";

    /// <summary>The map's accessible name.</summary>
    internal const string ContextWholeCanvasName = "The whole map";

    /// <summary>The map canvas's accessible name once bands are drawn: the bands top to bottom, each with what it holds.</summary>
    /// <param name="bands">Each band's title and what it holds ("2 decisions · 3 records"; empty for nothing).</param>
    /// <returns>"The whole map: Why (2 decisions), Product (2 features), Code (2 code files)".</returns>
    internal static string ContextWholeCanvasBands(IEnumerable<(string Title, string Meta)> bands) =>
        $"{ContextWholeCanvasName}: {string.Join(", ", bands.Select(b => b.Meta.Length > 0 ? $"{b.Title} ({b.Meta})" : b.Title))}";

    /// <summary>A kind and its count, in people's words.</summary>
    /// <param name="kind">The node kind.</param>
    /// <param name="count">How many.</param>
    /// <returns>"3 features", "5 code files".</returns>
    internal static string ContextWholeKindCount(string kind, int count) => string.Create(CultureInfo.InvariantCulture, $"{count} {KindWord(kind, count)}");

    private static string KindWord(string kind, int count) => (kind, count == 1) switch
    {
        ("feature", true) => "feature",
        ("feature", false) => "features",
        ("surface", true) => "screen",
        ("surface", false) => "screens",
        ("action", true) => "action",
        ("action", false) => "actions",
        ("thing", true) => "thing",
        ("thing", false) => "things",
        ("flow", true) => "flow",
        ("flow", false) => "flows",
        ("concept", true) => "concept",
        ("concept", false) => "concepts",
        ("decision", true) => "decision",
        ("decision", false) => "decisions",
        ("record", true) => "record",
        ("record", false) => "records",
        ("code", true) => "code file",
        ("code", false) => "code files",
        (_, _) => kind,
    };

    /// <summary>The line by the head when the live map was built degraded on structure (the stored reason follows).</summary>
    internal const string ContextStructurePrefix = "Degraded on structure: ";

    /// <summary>The line by the head when the live map was built under older map rules (the CLI's words).</summary>
    internal const string ContextRulesOlder = "Built under older map rules; a refresh will rebuild it (sindri context map refresh)";

    /// <summary>The name of the list of the map's items.</summary>
    internal const string ContextMapItems = "Map items";

    /// <summary>One item of that list: what it is called and what it is.</summary>
    /// <param name="label">The words the map shows.</param>
    /// <param name="what">The kind, or how many items a feature holds.</param>
    /// <returns>"Tab groups, feature".</returns>
    internal static string ContextMapItemName(string label, string what) => $"{label}, {what}";

    /// <summary>The heading of the entry band of an opened area.</summary>
    internal const string ContextAreaEntry = "Entry points";

    /// <summary>What the entry band holds.</summary>
    internal const string ContextAreaEntryWhat = "routes, jobs, middleware";

    /// <summary>The heading of the core band.</summary>
    internal const string ContextAreaCore = "Core";

    /// <summary>What the core band holds.</summary>
    internal const string ContextAreaCoreWhat = "services and domain logic";

    /// <summary>The heading of the data band.</summary>
    internal const string ContextAreaData = "Data and effects";

    /// <summary>What the data band holds.</summary>
    internal const string ContextAreaDataWhat = "tables, events";

    /// <summary>What an empty band says.</summary>
    internal const string ContextAreaNone = "none in this area";

    /// <summary>The Core band's Requests sub-group.</summary>
    internal const string ContextAreaGroupRequests = "Requests";

    /// <summary>The Core band's Services sub-group.</summary>
    internal const string ContextAreaGroupServices = "Services and rules";

    /// <summary>The Core band's Responses sub-group.</summary>
    internal const string ContextAreaGroupResponses = "Responses";

    /// <summary>The bar over an area's canvas.</summary>
    /// <param name="nodes">How many nodes the area draws.</param>
    /// <param name="inView">How many of them are on screen.</param>
    /// <returns>"40 nodes · 38 in view".</returns>
    internal static string ContextAreaBar(int nodes, int inView) => string.Create(CultureInfo.InvariantCulture, $"{nodes} nodes · {inView} in view");

    /// <summary>The fade at the foot of an area's canvas.</summary>
    /// <param name="count">How many nodes lie below the screen.</param>
    /// <returns>"2 more out of view".</returns>
    internal static string ContextAreaMoreOutOfView(int count) => string.Create(CultureInfo.InvariantCulture, $"{count} more out of view");

    /// <summary>The tooltip of a link.</summary>
    /// <param name="from">The first node's label.</param>
    /// <param name="to">The second node's label.</param>
    /// <returns>"A → B".</returns>
    internal static string ContextLinkTip(string from, string to) => $"{from} → {to}";
}
