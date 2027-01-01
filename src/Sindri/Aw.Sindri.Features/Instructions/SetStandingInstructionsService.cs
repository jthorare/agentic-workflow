using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Instructions;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Instructions;

/// <summary>Writes a text for the owner (at this computer or on a paired device): no agent session, no home Mate.</summary>
[AwCommand]
internal sealed class SetStandingInstructionsService(ICallerContextAccessor callers, IViewReader views, IStandingInstructions store)
    : IService<SetStandingInstructionsRequest, SetStandingInstructionsResponse>
{
    public async ValueTask<Result<SetStandingInstructionsResponse>> Handle(SetStandingInstructionsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.RefusalUnlessPerson(callers, "changing the standing instructions") is { } refused)
        {
            return refused;
        }

        var text = request.Text?.Trim();
        if (text is null || text.Length > StandingTexts.MaxLength)
        {
            return SindriErrors.InvalidInput.With($"a text holds at most {StandingTexts.MaxLength.ToString(CultureInfo.InvariantCulture)} characters");
        }

        var board = await Board(request.Board, cancellationToken).ConfigureAwait(false);
        if (board.IsError)
        {
            return board.Error;
        }

        var conflict = await CheckConcurrency(board.Value.Id, request.ExpectedSha256, cancellationToken).ConfigureAwait(false);
        if (conflict is not null)
        {
            return conflict;
        }

        var written = await store.Write(board.Value.Id, text, cancellationToken).ConfigureAwait(false);
        return written.IsError ? written.Error : new SetStandingInstructionsResponse(request.Board, text.Length);
    }

    private async ValueTask<Error?> CheckConcurrency(BoardId? board, string? expectedSha256, CancellationToken cancellationToken)
    {
        if (expectedSha256 is null)
        {
            return null;
        }

        var current = await store.Read(board, cancellationToken).ConfigureAwait(false);
        if (current.IsError)
        {
            return current.Error;
        }

        var stored = board is null ? current.Value.All : current.Value.Board;
        return string.Equals(StandingTexts.Sha256(stored), expectedSha256.Trim(), StringComparison.OrdinalIgnoreCase)
            ? null
            : SindriErrors.InstructionsConflict.With("The standing instructions changed since you read them. Reload before saving.");
    }

    // the board the text is for; no id is the general text
    private async ValueTask<Result<Target>> Board(string? named, CancellationToken cancellationToken)
    {
        if (named is null)
        {
            return new Target(Id: null);
        }

        if (!BoardId.TryFrom(named, out var id))
        {
            return SindriErrors.InvalidInput.With($"'{named}' is not a board id");
        }

        var found = await views.Get<BoardRow>(ViewNames.Boards, id.Value, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        return found.Value is null ? SindriErrors.BoardNotFound.With($"No board {named} (sindri board list shows them)") : new Target(id);
    }

    private sealed record Target(BoardId? Id);
}
