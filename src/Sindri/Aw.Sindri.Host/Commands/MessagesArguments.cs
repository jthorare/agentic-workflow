using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Messages;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// The arguments of the 'sindri messages' reads: the words, the valued flags a verb takes (each at most once) and '--json', in any order. A flag the verb
/// doesn't take, a flag without its value, a repeated flag or the wrong number of words is SND-CLI-003 with the verb's usage.
/// </summary>
/// <param name="Words">The words that are not flags, in order.</param>
/// <param name="Values">The valued flags.</param>
/// <param name="Json">Whether '--json' was given.</param>
internal sealed record MessagesArguments(IReadOnlyList<string> Words, IReadOnlyDictionary<string, string> Values, bool Json)
{
    /// <summary>The value of <paramref name="flag"/>, or null when it was not given.</summary>
    /// <param name="flag">The flag.</param>
    /// <returns>Its value.</returns>
    internal string? Value(string flag) => Values.GetValueOrDefault(flag);

    /// <summary>Reads the arguments.</summary>
    /// <param name="args">The arguments after the verb.</param>
    /// <param name="valued">The flags that take a value.</param>
    /// <param name="words">How many words the verb takes; -1 for one or more.</param>
    /// <param name="usage">The verb's usage line.</param>
    /// <returns>The arguments, or the refusal.</returns>
    internal static Result<MessagesArguments> Parse(string[] args, string[] valued, int words, string usage)
    {
        ArgumentNullException.ThrowIfNull(args);
        var found = new List<string>();
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var json = false;
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (valued.Contains(arg, StringComparer.Ordinal))
            {
                if (i + 1 >= args.Length || !values.TryAdd(arg, args[++i]))
                {
                    return Invalid($"'{arg}' needs one value", usage);
                }
            }
            else if (string.Equals(arg, "--json", StringComparison.Ordinal))
            {
                json = true;
            }
            else if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                return Invalid($"'{arg}' is not a flag of this verb", usage);
            }
            else
            {
                found.Add(arg);
            }
        }

        return Counted(found, words) ? new MessagesArguments(found, values, json) : Invalid(Wanted(words), usage);
    }

    /// <summary>'show &lt;conversation&gt; [--thread TS] [--before TS]': both ts are Slack ts, and '--before' pages a conversation window, not a thread.</summary>
    /// <param name="parsed">The parsed arguments.</param>
    /// <param name="usage">The verb's usage line.</param>
    /// <returns>The conversation, the thread and the before ts, or the refusal.</returns>
    internal static Result<(string Conversation, string? Thread, string? Before)> Show(MessagesArguments parsed, string usage)
    {
        ArgumentNullException.ThrowIfNull(parsed);
        var (thread, before) = (parsed.Value("--thread"), parsed.Value("--before"));
        if (thread is not null && before is not null)
        {
            return Invalid("'--before' pages a conversation window; a thread shows whole, so pass one of them", usage);
        }

        return (thread ?? before) is { } ts && !MessageTs.TryParse(ts, out _)
            ? Invalid($"'{ts}' is not a Slack ts (seconds, a dot and six digits)", usage)
            : (parsed.Words[0], thread, before);
    }

    private static bool Counted(List<string> found, int words) => words < 0 ? found.Count > 0 : found.Count == words;

    private static string Wanted(int words) => words switch
    {
        < 0 => "name the words to find",
        0 => "this verb takes no words",
        1 => "this verb takes one word",
        _ => $"this verb takes {words.ToString(CultureInfo.InvariantCulture)} words",
    };

    private static Error Invalid(string reason, string usage) => SindriErrors.InvalidInput.With($"{reason} (usage: sindri {usage})");
}
