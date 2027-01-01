using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.SkillCatalog;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Features.Boards;

/// <summary>Lists what a person can choose as a column's skill: Claude Code's installed skills, with the board's repo's own.</summary>
/// <param name="check">Finds the board's checkouts.</param>
/// <param name="skills">Reads the skill folders.</param>
/// <param name="scrubber">Takes secrets out of the descriptions.</param>
/// <param name="callers">The caller.</param>
[AwQuery]
internal sealed class ListColumnSkillsService(ColumnSkillCheck check, IAgentSkills skills, ITextScrubber scrubber, ICallerContextAccessor callers)
    : IService<ListColumnSkillsRequest, ListColumnSkillsResponse>
{
    private const int DescriptionMax = 200;

    public async ValueTask<Result<ListColumnSkillsResponse>> Handle(ListColumnSkillsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is null)
        {
            return SindriErrors.AuthRefused.With("a column's skills need a caller");
        }

        var found = await check.Checkouts(request.Board, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var (repo, checkouts) = found.Value;
        var listed = skills.List(checkouts).Where(static s => ColumnSkillLine.Name.IsMatch(s.Name)).Select(s => s with { Description = Short(scrubber.Scrub(s.Description)) }).ToList();
        return new ListColumnSkillsResponse(listed, checkouts.Count > 0 ? repo : null, repo is not null && checkouts.Count == 0);
    }

    // why: cut after the scrub, so a secret that crosses the cut is still seen whole
    private static string Short(string text) => text[..Math.Min(text.Length, DescriptionMax)];
}
