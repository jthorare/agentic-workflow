using System.Text;
using System.Text.RegularExpressions;
using Aw.Kernel.Testing;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>
/// The recorded Temporal histories under Workflows/Fixtures name no computer: the SDK writes "process@computer" as its identity and in the name of a sticky task
/// queue, and a fixture says "1@test" instead. Also inside the base64 payloads. A finding names the file and a count only, so that a red run does not print the name.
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

    // made-up names, in each place a recording holds the computer: an identity, a sticky task queue's name, and either of them inside a base64 payload
    [Theory]
    [InlineData("""{"identity": "7@4f2a9c"}""", 1)]
    [InlineData("""{"identity": "7@testbox"}""", 1)]
    [InlineData("""{"identity": "7@test-runner.local"}""", 1)]
    [InlineData("""{"lastWorkerIdentity": "7@buildbox"}""", 1)]
    [InlineData("""{"identity": "buildbox"}""", 1)]
    [InlineData("""{"name": "7@4f2a9c-0123456789abcdef0123456789abcdef"}""", 1)]
    [InlineData("""{"data": "eyJpZGVudGl0eSI6ICI3QDRmMmE5YyJ9"}""", 1)]
    [InlineData("""{"identity": "1@test", "workerIdentity": "test"}""", 0)]
    [InlineData("""{"identity": "worker"}""", 0)]
    [InlineData("""{"name": "1@test-0123456789abcdef0123456789abcdef"}""", 0)]
    [InlineData("""{"runId": "walk-test-1@1", "name": "walk-test-1@1"}""", 0)]
    public void A_computer_counts_and_nothing_else(string history, int names) => Assert.Equal(names, Names(history));

    private static int Names(string history)
    {
        var all = new StringBuilder(history);
        foreach (var data in Payload.Matches(history).Select(static m => m.Groups["data"].Value))
        {
            _ = all.Append(' ').Append(Encoding.UTF8.GetString(Convert.FromBase64String(data)));
        }

        var text = all.ToString();
        return Identity.Count(text) + StickyQueue.Count(text);
    }

    [GeneratedRegex("\"data\":\\s*\"(?<data>[A-Za-z0-9+/]+={0,2})\"", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 2000)]
    private static partial Regex Payload { get; }

    // an identity field may say '1@test', the 'test' a scrubbed recording says, the test worker's 'worker', or nothing
    [GeneratedRegex("\"(?:identity|[A-Za-z]+Identity)\":\\s*\"(?!(?:1@test|test|worker)?\")[^\"]*\"", RegexOptions.None, matchTimeoutMilliseconds: 2000)]
    private static partial Regex Identity { get; }

    // a sticky task queue is named 'identity-32 hex'; other names, such as a run id, do not start with 'digits@'
    [GeneratedRegex("\"name\":\\s*\"[0-9]+@(?!test(?:-[0-9a-f]{32})?\")[^\"]*\"", RegexOptions.None, matchTimeoutMilliseconds: 2000)]
    private static partial Regex StickyQueue { get; }
}
