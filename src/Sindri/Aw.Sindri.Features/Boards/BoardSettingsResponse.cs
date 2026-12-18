using Aw.Sindri.Core.Boards;

namespace Aw.Sindri.Features.Boards;

/// <summary>Response wrapping updated board settings (issue 5248).</summary>
internal sealed record BoardSettingsResponse(BoardRow Board, long Sequence);
