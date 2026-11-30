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

    // Every char.IsControl character: U+0000 to U+001F and U+007F to U+009F.
    private static readonly SearchValues<char> _controls = SearchValues.Create([.. Enumerable.Range(0, 0xA0).Select(static i => (char)i).Where(char.IsControl)]);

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

        // A control character (a tab, an ESC) would reach every terminal and log line that prints the reason.
        var control = reason.AsSpan().IndexOfAny(_controls);
        if (control >= 0)
        {
            return MetaErrors.Invalid.With($"--reason holds a control character (U+{(int)reason[control]:X4}): type it as plain text");
        }

        return reason.Length > MaxReasonLength
            ? MetaErrors.Invalid.With(string.Create(CultureInfo.InvariantCulture, $"--reason is {reason.Length} characters; at most {MaxReasonLength} fit"))
            : Unit.Value;
    }
}
