using Aw.Sindri.Core.CardContracts;

namespace Aw.Sindri.Features.Boards;

/// <summary>Previews a board column-to-workflow binding against a real or sample card without writing (issue 5248).</summary>
internal sealed record PreviewBoardBindingRequest(
    SaveBoardBindingRequest Binding,
    BoardCardRow SampleCard,
    string? FromColumn = null,
    string? ToColumn = null,
    string? ActionName = null);
