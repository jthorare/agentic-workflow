using System.Text.RegularExpressions;

namespace Aw.Sindri.Core.Workshop;

/// <summary>The port words of a step: '{port}' is its own port, '{port:api}' the one of the earlier server 'api'.</summary>
internal static partial class WorkshopPorts
{
    /// <summary>The servers a word names.</summary>
    /// <param name="word">A word of "run".</param>
    /// <returns>Each server's name; empty text for the step's own port.</returns>
    internal static IEnumerable<string> Find(string word) => Port.Matches(word).Select(static m => m.Groups["server"].Value);

    [GeneratedRegex("\\{port(?::(?<server>[^{}]*))?\\}", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Port { get; }
}
