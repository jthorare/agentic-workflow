using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>Pulls Linear issues from a project-backed board's Linear project onto the board as cards (POST /sindri/boards/{board}/sync-linear, 'sindri board sync &lt;board&gt;'; issue 5524).</summary>
/// <param name="Board">The board id ('brd_...').</param>
public sealed record SyncBoardLinearRequest(string Board) : ICommand<SyncBoardLinearResponse>;
