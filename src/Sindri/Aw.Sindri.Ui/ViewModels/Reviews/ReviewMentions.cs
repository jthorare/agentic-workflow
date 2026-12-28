using System.Text.RegularExpressions;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>
/// Puts the @mentions of a prefilled comment in backticks, so a model's words notify nobody and the person sees what goes out. A mention already in code
/// stays as it is.
/// </summary>
internal static partial class ReviewMentions
{
    /// <summary>The text with every mention outside code quoted.</summary>
    internal static string Quoted(string text)
    {
        // why: a backtick with no partner could pair with ours and leave the mention outside; a longer run of them can't
        var matches = Pattern.Matches(text);
        var mark = new string('`', matches.Any(static m => m.Groups["stray"].Success) ? matches.Max(static m => m.Groups["stray"].Length) + 1 : 1);
        return Pattern.Replace(text, found => found.Groups["name"].Success ? Code(text, found, mark) : found.Value);
    }

    private static string Code(string text, Match found, string mark)
    {
        var (start, end) = (found.Index, found.Index + found.Length);
        var before = start > 0 && text[start - 1] == '`' ? " " : string.Empty;
        var after = end < text.Length && text[end] == '`' ? " " : string.Empty;
        return before + mark + found.Value + mark + after;
    }

    // a fence or a code span first, so what it holds is kept (a span of one or two backticks ends with its paragraph, as on GitHub); then a backtick run with no partner; then a mention
    [GeneratedRegex(@"~~~[\s\S]*?~~~|(?<fence>(?<!`)```+(?!`))[\s\S]*?(?<!`)\k<fence>(?!`)|(?<ticks>(?<!`)``?(?!`))((?!\r?\n[ \t]*\r?\n)[\s\S])*?(?<!`)\k<ticks>(?!`)|(?<stray>`+)|(?<![A-Za-z0-9./])@(?<name>[A-Za-z0-9][A-Za-z0-9-]*(/[A-Za-z0-9._-]*[A-Za-z0-9_-])?)", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Pattern { get; }
}
