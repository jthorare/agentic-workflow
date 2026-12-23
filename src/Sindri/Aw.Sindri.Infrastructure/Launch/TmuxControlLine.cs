using System.Text.RegularExpressions;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// One command line for a control client. It exists only for a call <see cref="TmuxAllowlist"/> takes, so that list stays the one guard on what
/// Sindri runs on a tmux server, over a pipe as much as in a spawn.
/// </summary>
internal sealed partial class TmuxControlLine
{
    private TmuxControlLine(string text)
    {
        Text = text;
    }

    public string Text { get; }

    /// <summary>The line for a tmux call, or null when the list refuses it or an argument can't be quoted.</summary>
    /// <param name="list">The list the socket's owner decides.</param>
    /// <param name="args">The verb and its arguments.</param>
    /// <returns>The line, or null.</returns>
    public static TmuxControlLine? From(TmuxList list, IReadOnlyList<string> args) =>
        TmuxAllowlist.Check(list, args).IsSuccess && args.All(Quotable) ? new(string.Join(' ', args.Select(Quoted))) : null;

    private static bool Quotable(string arg) => Bare.IsMatch(arg) || (arg.AsSpan().IndexOfAny('\'', '\n', '\r') < 0);

    private static string Quoted(string arg) => Bare.IsMatch(arg) ? arg : "'" + arg + "'";

    [GeneratedRegex(@"^[A-Za-z0-9%_=:.,-]+\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Bare { get; }
}
