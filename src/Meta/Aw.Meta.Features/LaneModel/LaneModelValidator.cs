using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Meta.Core;

namespace Aw.Meta.Features.LaneModel;

internal sealed class LaneModelValidator : IValidator<LaneModelRequest>
{
    public Result<Unit> Validate(LaneModelRequest value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (string.IsNullOrWhiteSpace(value.Lane))
        {
            return MetaErrors.Invalid.With("a lane is required");
        }

        // Both go into another session's pane: a space, a line break or a control character in the model would type a different command.
        if (string.IsNullOrWhiteSpace(value.Model) || value.Model.Any(static c => char.IsWhiteSpace(c) || char.IsControl(c)))
        {
            return MetaErrors.Invalid.With("--model <name> is required and must be one word, as routing.models.claude-code lists it");
        }

        return value.Text is { } text && (string.IsNullOrWhiteSpace(text) || text.Any(char.IsControl))
            ? MetaErrors.Invalid.With("--text must be one non-blank line")
            : Unit.Value;
    }
}
