using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Features.Boards;

/// <summary>Lists the skills of a board's repo, from the same folders the save checks a name in (<see cref="ColumnSkillCheck"/>).</summary>
internal sealed class ListBoardSkillsService(ColumnSkillCheck check, IAgentSkills skills, ITextScrubber scrubber, ICallerContextAccessor callers)
    : IService<ListBoardSkillsRequest, ListBoardSkillsResponse>
{
    public async ValueTask<Result<ListBoardSkillsResponse>> Handle(ListBoardSkillsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is null)
        {
            return SindriErrors.AuthRefused.With("a board's skills need a caller");
        }

        var found = await check.Places(request.Board, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var (board, checkouts) = found.Value;
        var listed = skills.List([], sandboxed: false).Select(s => s with { Description = s.Description is { } text ? scrubber.Scrub(text) : null });
        return new ListBoardSkillsResponse(board.Id, board.Repo, checkouts.Count > 0, [.. listed]);
    }
}
