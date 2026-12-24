namespace Aw.Sindri.Features.Boards;

/// <summary>Dry-run preview answer for a column-to-workflow binding (issue 5248).</summary>
internal sealed record PreviewBoardBindingResponse(
    bool WouldDispatch,
    string? Code,
    string? Reason,
    int? PinnedRevision,
    string? PinnedSpecHash,
    string? PinnedRepo,
    IReadOnlyDictionary<string, string>? MappedInputs);
