using System.Buffers;
using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Meta.Core;

namespace Aw.Meta.Features.WorktreeKeep;

internal sealed class KeepWorktreeValidator : IValidator<KeepWorktreeRequest>
{
    /// <summary>The longest reason accepted: it is printed on one line of every sweep that keeps the tree.</summary>
    internal const int MaxReasonLength = 200;

    // Every char.IsControl character (U+0000 to U+001F and U+007F to U+009F), and the line and paragraph separators U+2028 and U+2029.
    private static readonly SearchValues<char> _unprintable = SearchValues.Create([.. Enumerable.Range(0, 0xA0).Select(static i => (char)i).Where(char.IsControl), '\u2028', '\u2029']);

    public Result<Unit> Validate(KeepWorktreeRequest value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (string.IsNullOrWhiteSpace(value.Path))
        {
            return MetaErrors.Invalid.With("a worktree path is required");
        }

        if (value.Release)
        {
            return value.Reason is null ? Unit.Value : MetaErrors.Invalid.With("--release and --reason can't be combined");
        }

        if (string.IsNullOrWhiteSpace(value.Reason))
        {
            return MetaErrors.Invalid.With("--reason is required: say what the tree is kept for (or pass --release)");
        }

        var reason = value.Reason.Trim();
        if (reason.AsSpan().IndexOfAny('\n', '\r') >= 0)
        {
            return MetaErrors.Invalid.With("--reason must be one line");
        }

        if (Unprintable(reason) is { } why)
        {
            return MetaErrors.Invalid.With(why);
        }

        return reason.Length > MaxReasonLength
            ? MetaErrors.Invalid.With(string.Create(CultureInfo.InvariantCulture, $"--reason is {reason.Length} characters; at most {MaxReasonLength} fit"))
            : Unit.Value;
    }

    // A control character (a tab, an ESC) would reach every terminal and log line that prints the reason, and U+2028 and U+2029 break
    // the line there. The text names the character by its code point and never prints it.
    private static string? Unprintable(string reason)
    {
        var at = reason.AsSpan().IndexOfAny(_unprintable);
        if (at < 0)
        {
            return null;
        }

        var kind = char.IsControl(reason[at]) ? "a control character" : "a line or paragraph separator";
        return $"--reason holds {kind} (U+{(int)reason[at]:X4}): type it as plain text";
    }
}
