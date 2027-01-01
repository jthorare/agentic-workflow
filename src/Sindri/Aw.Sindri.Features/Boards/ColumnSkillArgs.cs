using System.Text.RegularExpressions;

namespace Aw.Sindri.Features.Boards;

/// <summary>The fixed arguments a column rule types after its skill, such as '--no-champion'. The rule's author chose them; no card's text gets in.</summary>
internal static partial class ColumnSkillArgs
{
    internal const int Max = 200;

    // why: what may be typed is listed, so a quote, a shell character, a line break or a leading @ (a file mention) needs no rule of its own
    [GeneratedRegex(@"^-{0,2}[A-Za-z0-9][A-Za-z0-9._:/=,+-]*( -{0,2}[A-Za-z0-9][A-Za-z0-9._:/=,+-]*)*\z", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Form { get; }

    internal static bool Usable(string? args) => args is null || (args.Length <= Max && Form.IsMatch(args));
}
