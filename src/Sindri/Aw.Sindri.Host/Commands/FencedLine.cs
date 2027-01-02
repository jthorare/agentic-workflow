using Aw.Context.Core.Trust;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Host.Commands;

/// <summary>One line of text from outside for a verb's text output: the cut to length always comes before the fence, so it can't take the closing tag off.</summary>
internal static class FencedLine
{
    /// <summary>Escapes <paramref name="text"/> into one line of at most <paramref name="max"/> characters, then fences it when asked to or when the route already had.</summary>
    /// <param name="text">The plain text, or the route's whole fence around it, which is opened first.</param>
    /// <param name="max">The most characters of the line inside the fence.</param>
    /// <param name="served">The source of the route's fence.</param>
    /// <param name="source">The source of the fence this line gets.</param>
    /// <param name="fence">Fence a text the route didn't; one it did stays fenced either way.</param>
    /// <returns>The line.</returns>
    internal static string Of(string text, int max, string served, string source, bool fence)
    {
        var inner = UntrustedFence.Unwrap(served, text);
        var safe = SafeText.Line(SafeText.Escape(inner ?? text), max);
        return fence || inner is not null ? UntrustedFence.Wrap(source, author: null, safe) : safe;
    }
}
