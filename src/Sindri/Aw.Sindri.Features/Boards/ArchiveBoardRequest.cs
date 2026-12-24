using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>Archives (hides from active views and stops automation) or restores a board.</summary>
/// <param name="Board">The board's id.</param>
/// <param name="Archived">True to archive the board; false to restore it.</param>
internal sealed record ArchiveBoardRequest(string Board, bool Archived = true) : ICommand<ArchiveBoardResponse>;
