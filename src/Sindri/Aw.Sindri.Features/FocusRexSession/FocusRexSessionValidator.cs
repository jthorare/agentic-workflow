using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.FocusRexSession;

/// <summary>The id of the block: <see cref="RexBlockId"/>, so a flag ('-S', '-C', '-e'), a path or a '..' never reaches the Rex CLI.</summary>
internal sealed class FocusRexSessionValidator : IValidator<FocusRexSessionRequest>
{
    public Result<Unit> Validate(FocusRexSessionRequest value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return RexBlockId.IsValid(value.Block)
            ? Unit.Value
            : SindriErrors.InvalidInput.With("the Rex block id is 1 to 128 of letters, digits, '_', '.', ':' and '-', starting with a letter or digit, with no '..' (fix: copy it from the card's Rex link)");
    }
}
