using System.Globalization;
using System.Text.RegularExpressions;

namespace Aw.Sindri.Core.Workshop;

/// <summary>The port words of a step: '{port}' is its own port, '{port:api}' the one of the earlier server 'api'.</summary>
internal static partial class WorkshopPorts
{
    /// <summary>The servers a word names.</summary>
    /// <param name="word">A word of "run".</param>
    /// <returns>Each server's name; empty text for the step's own port.</returns>
    internal static IEnumerable<string> Find(string word) => Port.Matches(word).Select(static m => m.Groups["server"].Value);

    /// <summary>A word with its ports filled in.</summary>
    /// <param name="word">A word of "run".</param>
    /// <param name="port">The port of a server; asked with empty text for the step's own.</param>
    /// <returns>The word.</returns>
    internal static string Fill(string word, Func<string, int> port) => Port.Replace(word, m => port(m.Groups["server"].Value).ToString(CultureInfo.InvariantCulture));

    [GeneratedRegex("\\{port(?::(?<server>[^{}]*))?\\}", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Port { get; }
}
