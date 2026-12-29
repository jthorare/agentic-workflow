using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Features.Boards;

/// <summary>Refuses to save a column's skill that the board's repo does not have, so a wrong name shows at the save and not at the first card, and fixed arguments that hold a secret.</summary>
internal sealed class ColumnSkillCheck(BoardBindings bindings, BoardRepos repos, IAgentSkills skills, ITextScrubber scrubber)
{
    // why: with no repo, or no checkout of it here, there is no folder to look in; the card says it when the line is sent
    internal async ValueTask<Result<Unit>> Check(SaveBoardBindingRequest request, CancellationToken cancellationToken)
    {
        if (request.Skills is not { Count: > 0 } wanted)
        {
            return Unit.Value;
        }

        // why: the ledger keeps a rule for good, and the line would be refused at every card
        if (wanted.Any(HoldsSecret))
        {
            return SindriErrors.InvalidInput.With("a skill's fixed arguments hold text that looks like a secret; nothing was saved");
        }

        var found = await Checkouts(request.Board, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var (repo, checkouts) = found.Value;
        return checkouts.Count > 0 && Missing(wanted, checkouts) is { } missing
            ? SindriErrors.InvalidInput.With($"Claude Code loads no skill '{missing}' for {repo} (names match case); nothing was saved")
            : Unit.Value;
    }

    /// <summary>The board's repo and its checkouts on this computer; none for a board with no repo.</summary>
    internal async ValueTask<Result<(string? Repo, List<string> Paths)>> Checkouts(string boardId, CancellationToken cancellationToken)
    {
        var board = await bindings.LoadBoard(boardId, cancellationToken).ConfigureAwait(false);
        if (board.IsError || board.Value.Repo is not { } repo)
        {
            return board.IsError ? board.Error : Results.Success<(string?, List<string>)>((null, []));
        }

        var read = await repos.Read(cancellationToken).ConfigureAwait(false);
        return read.IsError
            ? read.Error
            : Results.Success<(string?, List<string>)>(
                (repo, [.. read.Value.Where(r => string.Equals(r.Repo, repo, StringComparison.OrdinalIgnoreCase)).Select(static r => r.Checkout.Path)]));
    }

    private bool HoldsSecret(BoardColumnSkill? skill) => skill?.Args is { } args && !string.Equals(scrubber.Scrub(args), args, StringComparison.Ordinal);

    // why: a name of the wrong form is the save's own refusal, with its own words
    private string? Missing(IReadOnlyList<BoardColumnSkill> wanted, List<string> checkouts) =>
        wanted.Select(static s => s?.Skill).FirstOrDefault(name => name is not null && ColumnSkillLine.Name.IsMatch(name) && !skills.Installed(name, checkouts, sandboxed: false));
}
