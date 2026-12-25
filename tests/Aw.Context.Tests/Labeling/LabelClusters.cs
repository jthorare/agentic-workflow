using System.Globalization;
using Aw.Context.Core.Extract;
using Aw.Context.Core.Models;

namespace Aw.Context.Tests.Labeling;

/// <summary>The made-up clusters the token cap tests label: 'c00' onwards, one file each, all with the file-derived name 'tabs'.</summary>
internal static class LabelClusters
{
    internal static string Id(int i) => string.Create(CultureInfo.InvariantCulture, $"c{i:D2}");

    internal static List<FileCluster> Clusters(int count) =>
        [.. Enumerable.Range(0, count).Select(static i => new FileCluster(ClusterId.From(Id(i)), [string.Create(CultureInfo.InvariantCulture, $"src/f{i}/a.ts")], 0.7) { FileName = "tabs" })];

    /// <summary>The ids of the clusters a model request asks about.</summary>
    internal static List<string> Asked(ModelRequest request) =>
        [.. Enumerable.Range(0, 100).Select(Id).Where(id => request.Prompt.Contains('\n' + id + ": ", StringComparison.Ordinal))];
}
