using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Meta.Core;

namespace Aw.Meta.Features.WorktreeKeep;

internal sealed class KeepWorktreeValidator : IValidator<KeepWorktreeRequest>
{
    /// <summary>The longest reason accepted: it is printed on one line of every sweep that keeps the tree.</summary>
    internal const int MaxReasonLength = 200;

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

        return reason.Length > MaxReasonLength
            ? MetaErrors.Invalid.With(string.Create(CultureInfo.InvariantCulture, $"--reason is {reason.Length} characters; at most {MaxReasonLength} fit"))
            : Unit.Value;
    }
}
