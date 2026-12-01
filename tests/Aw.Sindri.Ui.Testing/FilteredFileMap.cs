using System.Net;
using System.Text.Json.Nodes;
using Aw.Sindri.Ui.Api.Context;

namespace Aw.Sindri.Ui.Testing;

/// <summary>A fake server's answer to a file-map filter: the entries of a folder body whose path holds the text, capped like the real one, with the repo's file count in the totals.</summary>
internal static class FilteredFileMap
{
    /// <summary>How many files the pretend repo holds in all.</summary>
    public const int RepoFiles = 22_214;

    /// <summary>The most matches one answer holds.</summary>
    public const int Cap = 200;

    /// <summary>Answers a folder read with the folder body and a filtered read with the matches among the body's entries.</summary>
    /// <param name="folder">The folder body served to a read with no filter.</param>
    /// <returns>The responder for <see cref="FakeSindriApi.FileMapResponder"/>.</returns>
    public static Func<FileMapQuery, RouteAnswer> Over(JsonObject folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        return query => string.IsNullOrEmpty(query.Filter) ? new RouteAnswer(HttpStatusCode.OK, folder.ToJsonString()) : Hits(folder, query.Filter);
    }

    /// <summary>The filtered answer: matches in the body's order, at most <see cref="Cap"/>, the full count in total.</summary>
    /// <param name="folder">The folder body whose entries are the repo's files.</param>
    /// <param name="filter">The text.</param>
    /// <returns>The answer.</returns>
    public static RouteAnswer Hits(JsonObject folder, string filter)
    {
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(filter);
        var all = folder["entries"]!.AsArray().Where(e => ((string)e!["path"]!).Contains(filter, StringComparison.OrdinalIgnoreCase)).Select(e => e!.DeepClone()).ToList();
        var body = (JsonObject)folder.DeepClone();
        body["path"] = string.Empty;
        body["entries"] = new JsonArray([.. all.Take(Cap)]);
        body["unmapped"] = new JsonArray();
        body["suggested"] = new JsonArray();
        body["nextCursor"] = null;
        body["total"] = all.Count;
        body["totals"] = new JsonObject { ["files"] = RepoFiles, ["mapped"] = 0, ["suggested"] = 0, ["unmapped"] = RepoFiles };
        return new RouteAnswer(HttpStatusCode.OK, body.ToJsonString());
    }
}
