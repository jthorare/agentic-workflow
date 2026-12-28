using System.Text.Json;
using System.Text.RegularExpressions;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>Makes a line of an app's output fit to show: no control characters, no value of a settings file, no known kind of secret, and not longer than a screen needs.</summary>
/// <param name="scrubber">Takes out the known kinds of secrets.</param>
internal sealed partial class WorkshopMask(ITextScrubber scrubber)
{
    private const int MaxLength = 2000;
    private const int AnywhereLength = 4;
    private const string Taken = "[setting]";

    private readonly Lock _gate = new();
    private readonly HashSet<string> _values = new(StringComparer.Ordinal);
    private string[] _longestFirst = [];

    /// <summary>Adds the values of a settings file: each as it is, as JSON and as a URL write it, and each line of a longer one.</summary>
    /// <param name="values">The values.</param>
    internal void Hide(IEnumerable<string> values)
    {
        lock (_gate)
        {
            foreach (var value in values.SelectMany(static v => v.Split('\n')).Select(static v => v.Trim()).Where(static v => v.Length > 0))
            {
                _values.UnionWith([value, JsonEncodedText.Encode(value).ToString(), Uri.EscapeDataString(value)]);
            }

            Volatile.Write(ref _longestFirst, [.. _values.OrderByDescending(static v => v.Length)]);
        }
    }

    /// <summary>The line as it may be shown.</summary>
    /// <param name="line">The line.</param>
    /// <returns>The safe line.</returns>
    internal string Show(string line)
    {
        var text = Control.Replace(Escape.Replace(line, string.Empty), string.Empty);
        foreach (var value in Volatile.Read(ref _longestFirst))
        {
            // why: a short value such as '1' is taken out only where it stands alone, or it would eat half of every line
            text = value.Length >= AnywhereLength
                ? text.Replace(value, Taken, StringComparison.Ordinal)
                : Regex.Replace(text, "(?<![A-Za-z0-9_])" + Regex.Escape(value) + "(?![A-Za-z0-9_])", Taken, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        }

        text = scrubber.Scrub(text);
        return text.Length <= MaxLength ? text : text[..MaxLength] + "…";
    }

    [GeneratedRegex("\\x1b(?:\\[[0-?]*[ -/]*[@-~]|\\][^\\x07\\x1b]*(?:\\x07|\\x1b\\\\)?|.)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Escape { get; }

    [GeneratedRegex("[\\p{Cc}\\p{Cf}-[\\t]]", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Control { get; }
}
