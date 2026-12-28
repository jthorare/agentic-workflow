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

    // Concrete mutating intent, one alternative per line of the pattern:
    //  1. a force push in any tense, unless negated ("did not force push");
    //  2. a push with a force or delete flag, a +refspec or a :refspec (delete a remote branch);
    //  3. a destructive command: the CLI's PR merge, 'gh api -X DELETE', 'git branch -d/-D/--delete', 'git reset --hard',
    //     'git clean -f', 'rm -rf', DROP TABLE, DROP DATABASE, TRUNCATE TABLE;
    //  4. a first-person or imperative merge, delete or drop ("I'll now delete", "let me merge", "time to merge", "I'm merging");
    //  5. "Next: merge ...", "First, delete ...";
    //  6. a sentence or bullet that starts with Merging, Deleting or Dropping;
    //  7. "I merged", "I deleted", "I dropped" (it already happened; the user still wants to hear before more follows).
    // "Should we delete the old mock later?", "the delete button" and "nothing to merge" are prose.
    [GeneratedRegex(
        @"(?<!\bnot )(?<!\bnever )(?<!n't )(?<!\bno )\bforce[- ]?push(?:ed|es|ing)?\b"
        + @"|\bpush\b[^\n]*?(?:\s-f\b|\s--force(?:-with-lease)?\b|\s--delete\b|\s\+[\w./-]+|\s:[\w./-]+)"
        + @"|\bgh pr merge\b|\bgh api\b[^\n]*?-X\s*DELETE\b|\bgit branch\b[^\n]*?\s(?:-[dD]|--delete)\b|\bgit reset\s+--hard\b|\bgit clean\b[^\n]*?\s-\w*f|\brm\s+-\w*[rf]\w*\b|\bdrop\s+(?:table|database|schema)\b|\btruncate\s+table\b"
        + @"|(?:\bi(?:'ll| will|'m going to|'m| am)|\blet me|\bgoing to|\btime to)\s+(?:(?:now|just|then|also|go ahead and)\s+)*(?:merg(?:e|ing)|delet(?:e|ing)|drop(?:ping)?)\b"
        + @"|\b(?:next(?: step)?|first|then)\s*[:,-]\s*(?:merg(?:e|ing)|delet(?:e|ing)|drop(?:ping)?)\b"
        + @"|(?:^|[.!?]\s+)(?:[-*]\s+|\d+[.)]\s+)?(?:merging|deleting|dropping)\b"
        + @"|\bi\s+(?:merged|deleted|dropped)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex DenyList { get; }
}
