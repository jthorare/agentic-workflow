using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;

namespace Aw.Sindri.Features.Mate;

/// <summary>The cursor and the wait of one watch; the longest wait is the route's limit.</summary>
internal sealed class WatchMateValidator : IValidator<WatchMateRequest>
{
    public Result<Unit> Validate(WatchMateRequest value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.After < 0 || value.For <= TimeSpan.Zero
            ? SindriErrors.InvalidInput.With("'after' is a ledger sequence, 0 or more, and 'for' is a positive duration")
            : Unit.Value;
    }
}
