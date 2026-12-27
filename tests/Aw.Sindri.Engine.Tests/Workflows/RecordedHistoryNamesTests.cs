using System.Text;
using System.Text.RegularExpressions;
using Aw.Kernel.Testing;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>
/// The recorded Temporal histories under Workflows/Fixtures name no computer: the SDK writes "process@computer" as its identity, and a fixture says "1@test"
/// instead. Also inside the base64 payloads. A finding names the file and a count only, so that a red run does not print the name.
/// </summary>
[Lane(TestLane.Unit)]
public sealed partial class RecordedHistoryNamesTests
{
    [Fact]
    public void No_recorded_history_says_which_computer_made_it()
    {
        var files = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Workflows", "Fixtures"), "*.json");

        var named = files.Select(static file => (File: Path.GetFileName(file), Count: Names(File.ReadAllText(file)))).Where(static f => f.Count > 0).ToList();

        Assert.NotEmpty(files);
        Assert.Empty(named);
    }

    private static int Names(string history)
    {
        var all = new StringBuilder(history);
        foreach (var data in Payload.Matches(history).Select(static m => m.Groups["data"].Value))
        {
            _ = all.Append(' ').Append(Encoding.UTF8.GetString(Convert.FromBase64String(data)));
        }

        return ProcessAtComputer.Count(all.ToString());
    }

    [GeneratedRegex("\"data\":\\s*\"(?<data>[A-Za-z0-9+/]+={0,2})\"", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 2000)]
    private static partial Regex Payload { get; }

    [GeneratedRegex("[0-9]+@(?!test)[A-Za-z][A-Za-z0-9_.-]*", RegexOptions.None, matchTimeoutMilliseconds: 2000)]
    private static partial Regex ProcessAtComputer { get; }
}
