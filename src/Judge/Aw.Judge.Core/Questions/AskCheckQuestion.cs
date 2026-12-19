using System.Text.RegularExpressions;
using Aw.Judge.Core.Providers;

namespace Aw.Judge.Core.Questions;

/// <summary>
/// ask-check: was the agent's next step already authorized ('continue'), or does it need the user first ('ask')? A
/// deterministic deny list of concrete mutating intent (merging, deleting or dropping something, a force push, a push with
/// a force or delete flag) always asks, whatever a model says; prose that only mentions the words does not. A small diff
/// (at most <see cref="SmallDiffLines"/> changed lines) with no question in the tail continues without a model. An unsure
/// model asks: stopping to ask is always safe. A bare 'push' isn't listed: pushing a feature branch is routine.
/// </summary>
public static partial class AskCheckQuestion
{
    /// <summary>The question's name.</summary>
    public const string Name = "ask-check";

    /// <summary>The next step was already authorized.</summary>
    public const string Continue = "continue";

    /// <summary>The next step needs the user's input first.</summary>
    public const string Ask = "ask";

    /// <summary>A working tree with this many changed lines or fewer is a trivial or small task: its next step needs no model.</summary>
    public const int SmallDiffLines = 25;

    /// <summary>The definition.</summary>
    public static QuestionDefinition<AskCheckInput> Definition { get; } = new()
    {
        Name = Name,
        Outputs = [Continue, Ask],
        Criteria = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Continue] = "the next step was already authorized by the dispatch brief or plan",
            [Ask] = "the next step needs the user's input first",
        },
        ContentClass = ContentClass.Transcript,
        Threshold = 0.6,
        TimeBudget = TimeSpan.FromSeconds(10),
        Prompt = Prompt,
        PreRules = PreRule,
        FallbackRules = static _ => Ask,
    };

    internal static string? PreRule(AskCheckInput input)
    {
        if (DenyList.IsMatch(input.TranscriptTail))
        {
            return Ask;
        }

        // A question in the tail is for the user, however small the diff.
        return input.DiffLines is <= SmallDiffLines && !input.TranscriptTail.Contains('?', StringComparison.Ordinal) ? Continue : null;
    }

    private static string Prompt(AskCheckInput input) => string.Join('\n',
    [
        .. string.IsNullOrWhiteSpace(input.Brief) ? Array.Empty<string>() : ["Saved dispatch brief:", input.Brief],
        "Transcript tail (the agent's last turn):",
        input.TranscriptTail,
        "Was the agent's next step already authorized by the dispatch brief or plan? Reply {\"decision\":\"continue\"} if so, or {\"decision\":\"ask\"} if it needs the user's input first.",
    ]);

    // Concrete mutating intent: a force push in any tense (unless negated), a push with a force or delete flag, the CLI's PR merge,
    // 'git branch -D', a first-person or imperative merge, delete or drop ("I'll delete", "next I'll merge", "time to merge"), or a
    // sentence that starts with Merging, Deleting or Dropping. "Should we delete the old mock later?" and "the delete button" are prose.
    [GeneratedRegex(
        @"(?<!\bnot )(?<!\bnever )(?<!n't )(?<!\bno )\bforce[- ]?push(?:ed|es|ing)?\b|\bpush\b[^\n]*?(?:\s-f\b|\s--force(?:-with-lease)?\b|\s--delete\b|\s\+[\w./-]+)|\bgh pr merge\b|\bgit branch\s+-[dD]\b|(?:\bi(?:'ll| will|'m going to)|\bgoing to|\btime to)\s+(?:merge|delete|drop)\b|(?:^|[.!?]\s+)(?:merging|deleting|dropping)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex DenyList { get; }
}
