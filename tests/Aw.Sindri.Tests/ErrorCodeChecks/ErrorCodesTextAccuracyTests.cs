using System.Text.RegularExpressions;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Host.Commands;

namespace Aw.Sindri.Tests.ErrorCodeChecks;

/// <summary>
/// Guards error titles and CLI help against naming commands that <see cref="CommandTable"/> does not route or causes that
/// omit another condition returning the same code (#7356).
/// </summary>
public sealed partial class ErrorCodesTextAccuracyTests
{
    [GeneratedRegex(@"(?<![A-Za-z0-9-])sindri\s+(?<verb>[a-z][a-z0-9-]*)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex SindriVerb { get; }

    [GeneratedRegex(@"\[(?<first>""[a-z0-9-]+""(?:\s+or\s+""[a-z0-9-]+"")*)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ArmFirstToken { get; }

    [GeneratedRegex(@"""(?<verb>[a-z0-9-]+)""", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex QuotedVerb { get; }

    [Fact, Trait("Lane", "unit")]
    public void Every_sindri_command_named_in_error_titles_is_routed_by_CommandTable()
    {
        var routed = RoutedTopLevelVerbs();
        var missing = new List<string>();
        foreach (var error in SindriErrors.All)
        {
            foreach (Match match in SindriVerb.Matches(error.Title))
            {
                var verb = match.Groups["verb"].Value;
                if (!routed.Contains(verb))
                {
                    missing.Add($"{error.Code}: sindri {verb}");
                }
            }
        }

        Assert.True(missing.Count == 0, $"Error titles name commands CommandTable does not route: {string.Join(", ", missing)}");
    }

    [Fact, Trait("Lane", "unit")]
    public void Every_sindri_command_listed_in_Usage_is_routed_by_CommandTable()
    {
        var routed = RoutedTopLevelVerbs();
        var workflowSubcommands = RoutedWorkflowSubcommands();
        var missing = new List<string>();
        foreach (var raw in Usage.Text.Split('\n'))
        {
            var line = raw.Trim().Replace("usage: ", string.Empty, StringComparison.Ordinal);
            if (!line.StartsWith("sindri ", StringComparison.Ordinal))
            {
                continue;
            }

            var tokens = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length < 2 || tokens[1].StartsWith('[') || tokens[1].StartsWith('<'))
            {
                continue;
            }

            var verb = tokens[1];
            if (!routed.Contains(verb))
            {
                missing.Add($"sindri {verb}");
                continue;
            }

            if (string.Equals(verb, "workflow", StringComparison.Ordinal) && tokens.Length >= 3 && !workflowSubcommands.Contains(tokens[2]))
            {
                missing.Add($"sindri workflow {tokens[2]}");
            }
        }

        Assert.True(missing.Count == 0, $"Usage lists commands CommandTable does not route: {string.Join(", ", missing)}");
    }

    [Fact, Trait("Lane", "unit")]
    public void Connection_and_messages_errors_do_not_name_nonexistent_sindri_messages_command()
    {
        Assert.DoesNotContain("sindri messages", SindriErrors.ConnectionNameReserved.Title, StringComparison.Ordinal);
        Assert.DoesNotContain("sindri messages", SindriErrors.MessagesNotConnected.Title, StringComparison.Ordinal);
        Assert.DoesNotContain("sindri messages", SindriErrors.MessagesTokenInvalid.Title, StringComparison.Ordinal);
        Assert.DoesNotContain("sindri messages", SindriErrors.MessagesConversationUnknown.Title, StringComparison.Ordinal);

        var reserved = ConnectionName.ParseUnreserved("slack:messages");
        Assert.True(reserved.IsError);
        Assert.Equal(SindriErrors.ConnectionNameReserved.Code, reserved.Error.Code);
        Assert.DoesNotContain("sindri messages", reserved.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Launch_error_titles_cover_all_causes_that_return_those_codes()
    {
        Assert.Contains("timed out", SindriErrors.LaunchTimedOut.Title, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("tmux", SindriErrors.LaunchTimedOut.Title, StringComparison.OrdinalIgnoreCase);

        Assert.Contains("slot", SindriErrors.LaunchSessionWait.Title, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("memory", SindriErrors.LaunchSessionWait.Title, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("already has an agent", SindriErrors.LaunchSessionWait.Title, StringComparison.OrdinalIgnoreCase);
    }

    private static HashSet<string> RoutedTopLevelVerbs()
    {
        var commandsDir = Path.Combine(RepoRoot(), "src", "Sindri", "Aw.Sindri.Host", "Commands");
        var dispatch = Slice(File.ReadAllText(Path.Combine(commandsDir, "CommandTable.cs")), "return args switch", "_ => await UnknownVerb");
        var early = Slice(File.ReadAllText(Path.Combine(commandsDir, "CommandTable.Containers.cs")), "switch (args)", "default:");
        var verbs = new HashSet<string>(StringComparer.Ordinal);
        CollectFirstTokens(dispatch, verbs);
        CollectFirstTokens(early, verbs);
        return verbs;
    }

    private static HashSet<string> RoutedWorkflowSubcommands()
    {
        var source = File.ReadAllText(Path.Combine(RepoRoot(), "src", "Sindri", "Aw.Sindri.Host", "Commands", "WorkflowCommandTable.cs"));
        var run = Slice(source, "internal static Task<int> Run(", "_ => output.Error");
        var verbs = new HashSet<string>(StringComparer.Ordinal);
        CollectFirstTokens(run, verbs);
        return verbs;
    }

    private static void CollectFirstTokens(string switchBody, HashSet<string> verbs)
    {
        foreach (Match arm in ArmFirstToken.Matches(switchBody))
        {
            foreach (Match quoted in QuotedVerb.Matches(arm.Groups["first"].Value))
            {
                _ = verbs.Add(quoted.Groups["verb"].Value);
            }
        }
    }

    private static string Slice(string source, string startMarker, string endMarker)
    {
        var start = source.IndexOf(startMarker, StringComparison.Ordinal);
        Assert.True(start >= 0, $"Missing marker '{startMarker}'.");
        var end = source.IndexOf(endMarker, start, StringComparison.Ordinal);
        Assert.True(end > start, $"Missing marker '{endMarker}' after '{startMarker}'.");
        return source[start..end];
    }

    private static string RepoRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "AgenticWorkflow.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("No AgenticWorkflow.slnx above the test's base directory.");
    }
}
