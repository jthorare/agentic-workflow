using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

namespace Aw.Sindri.Ui.Tests.ReviewPage;

/// <summary>The big diff the virtualization and performance tests serve. A file of its own because Aw.Sindri.Ui.Frames.Pages.Tests links it.</summary>
internal static class ReviewDiffFixture
{
    // The full golden with one open group of `fileTotal` added files, `linesPerFile` lines each.
    internal static string BigDiff(int fileTotal, int linesPerFile)
    {
        var json = ReviewPageFixture.Golden("full");
        var files = new JsonArray();
        for (var f = 0; f < fileTotal; f++)
        {
            var patch = new StringBuilder(string.Create(CultureInfo.InvariantCulture, $"@@ -0,0 +1,{linesPerFile} @@"));
            for (var l = 1; l <= linesPerFile; l++)
            {
                patch.Append(CultureInfo.InvariantCulture, $"\n+var line{l} = {l};");
            }

            files.Add(new JsonObject
            {
                ["path"] = FilePath(f),
                ["status"] = "added",
                ["previousPath"] = null,
                ["similarity"] = null,
                ["additions"] = linesPerFile,
                ["deletions"] = 0,
                ["patch"] = patch.ToString(),
                ["omitted"] = null,
                ["note"] = null,
                ["url"] = "https://github.com/acme/api/pull/2071/files#diff-" + f.ToString(CultureInfo.InvariantCulture),
            });
        }

        json["diff"]!["fileCount"] = fileTotal;
        json["diff"]!["groups"] = new JsonArray(new JsonObject { ["name"] = "Core", ["folded"] = false, ["files"] = files });
        return json.ToJsonString();
    }

    internal static string FilePath(int file) => string.Create(CultureInfo.InvariantCulture, $"src/Big/F{file:00}.cs");
}
