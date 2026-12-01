using System.Globalization;
using System.Text;

namespace Aw.Sindri.Ui.Api.Context;

/// <summary>The paths of the context routes (context spec §8). A key, a path or an anchor is only ever a query value, escaped, never a path segment.</summary>
internal static class ContextRoutes
{
    private const string Root = "/sindri/context";

    /// <summary>POST and GET /sindri/context/map/review.</summary>
    internal const string Review = Root + "/map/review";

    /// <summary>GET /sindri/context/map/publish.</summary>
    internal const string MapPublish = Root + "/map/publish";

    /// <summary>QUERY /sindri/context/pages/preview: the paste is the JSON body.</summary>
    internal const string PagesPreview = Root + "/pages/preview";

    /// <summary>GET /sindri/context/sources.</summary>
    internal const string Sources = Root + "/sources";

    /// <summary>QUERY /sindri/context/lenses: the anchors travel as the JSON body, so the list has no length limit.</summary>
    internal const string Lenses = Root + "/lenses";

    internal static string WholeMap(WholeMapQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        var parts = new List<string>();
        Add(parts, "detail", query.Detail);
        Add(parts, "area", query.Area);
        Add(parts, "repo", query.Repo);
        Add(parts, "concept", query.Concept);
        Add(parts, "tab", query.ConceptTab);
        parts.AddRange(query.Locate.Select(k => "locate=" + Uri.EscapeDataString(k)));
        if (query.Draft)
        {
            parts.Add("draft=true");
        }

        if (query.Page > 1)
        {
            parts.Add("page=" + query.Page.ToString(CultureInfo.InvariantCulture));
        }

        if (query.PagesInNoConcept)
        {
            parts.Add("pagesInNoConcept=true");
        }

        Add(parts, "mapVersion", query.MapVersion);
        return With(Root + "/map/whole", parts);
    }

    internal static string Concepts(ConceptsQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        var parts = new List<string>();
        Add(parts, "repo", query.Repo);
        Add(parts, "cursor", query.Cursor);
        parts.AddRange(Limit(query.Limit));
        Add(parts, "q", query.Q);
        return With(Root + "/concepts", parts);
    }

    internal static string Pages(PagesQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        var parts = new List<string>();
        Add(parts, "repo", query.Repo);
        Add(parts, "concept", query.Concept);
        Add(parts, "marks", query.Marks);
        Add(parts, "q", query.Q);
        Add(parts, "page", query.Page);
        parts.AddRange(Limit(query.Limit));
        if (query.Offset is { } offset)
        {
            parts.Add("offset=" + offset.ToString(CultureInfo.InvariantCulture));
        }

        return With(Root + "/pages", parts);
    }

    internal static string ConceptGlossary(ConceptGlossaryQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        var parts = new List<string>();
        Add(parts, "repo", query.Repo);
        Add(parts, "mapVersion", query.MapVersion);
        return With(Root + "/concepts/glossary", parts);
    }

    // The characters one row adds to a pin-suggest query: its line= and its def= (counted even when empty, the worst case) and their separators.
    internal static int PinSuggestRowSize(PinSuggestLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return "line=".Length + Uri.EscapeDataString(line.Name).Length + 1 + "def=".Length + Uri.EscapeDataString(line.Definition ?? string.Empty).Length + 1;
    }

    internal static string PinSuggest(PinSuggestQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        var parts = new List<string>();
        Add(parts, "repo", query.Repo);
        Add(parts, "concept", query.Concept);
        Add(parts, "search", query.Search);
        if (query.Search is { Length: 0 })
        {
            parts.Add("search=");   // present but empty: every feature (the picker's first look)
        }

        parts.AddRange(Limit(query.Limit));
        var lines = query.Lines ?? [];
        parts.AddRange(lines.Select(l => "line=" + Uri.EscapeDataString(l.Name)));
        if (lines.Any(l => !string.IsNullOrEmpty(l.Definition)))
        {
            parts.AddRange(lines.Select(l => "def=" + Uri.EscapeDataString(l.Definition ?? string.Empty)));   // by index: an empty value keeps the line's place
        }

        return With(Root + "/pins/suggest", parts);
    }

    internal static string Pins(string repo)
    {
        var parts = new List<string>();
        Add(parts, "repo", repo);
        return With(Root + "/pins", parts);
    }

    /// <summary>QUERY /sindri/context/code: the anchors travel as the JSON body.</summary>
    internal const string Code = Root + "/code";

    internal static string FileMap(FileMapQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        var parts = new List<string> { "repo=" + Uri.EscapeDataString(query.Repo) };
        Add(parts, "path", query.Path);
        if (query.UnmappedOnly)
        {
            parts.Add("unmapped=true");
        }

        if (query.Draft)
        {
            parts.Add("draft=true");
        }

        Add(parts, "cursor", query.Cursor);
        parts.AddRange(Limit(query.Limit));
        return With(Root + "/filemap", parts);
    }

    internal static string ReviewQueue(int? limit) => With(Review, Limit(limit));

    internal static string ReviewHistory(int? limit) => With(Review + "/history", Limit(limit));

    internal static string MapStatus(string? anchor)
    {
        var parts = new List<string>();
        Add(parts, "anchor", anchor);
        return With(Root + "/map", parts);
    }

    // The anchor lookup reads only the anchors and suggestions, so it asks for a window of one record: the host fetches and cleans one record, not every match (#3524).
    internal static string QueryAnchors(string text, string? concept = null)
    {
        var parts = new List<string> { "q=" + Uri.EscapeDataString(text) };
        Add(parts, "concept", concept);
        parts.AddRange(Limit(1));
        return With(Root + "/query", parts);
    }

    internal static string Search(ContextSearchQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        var parts = new List<string> { "q=" + Uri.EscapeDataString(query.Q) };
        parts.AddRange(Limit(query.Limit));
        Add(parts, "repo", query.Repo);
        return With(Root + "/search", parts);
    }

    internal static string Node(string key) => With(Root + "/node", ["key=" + Uri.EscapeDataString(key)]);

    private static List<string> Limit(int? limit) => limit is { } n ? [string.Create(CultureInfo.InvariantCulture, $"limit={n}")] : [];

    private static void Add(List<string> parts, string name, string? value)
    {
        if (!string.IsNullOrEmpty(value))
        {
            parts.Add($"{name}={Uri.EscapeDataString(value)}");
        }
    }

    private static string With(string path, List<string> parts) => parts.Count == 0 ? path : new StringBuilder(path).Append('?').AppendJoin('&', parts).ToString();
}
