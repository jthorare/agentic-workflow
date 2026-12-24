using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>Request to sync a board's live sessions into a direct horizontal Rex Wall session (boards spec PR 12).</summary>
/// <param name="Board">The board identifier to sync.</param>
/// <param name="Rebuild">True when <c lang="text">--rebuild</c> should kill and recreate an existing wall session.</param>
public sealed record SyncRexWallRequest(string Board, bool Rebuild = false) : ICommand<SyncRexWallResponse>;
