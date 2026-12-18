using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.Api;

/// <summary>The board calls (<see cref="SindriApiClient"/>, continued). Open in Rex is sent once.</summary>
internal sealed partial class SindriApiClient
{
    /// <inheritdoc />
    public Task<Result<BoardsView>> ListBoards(Uri api, CancellationToken cancellationToken) =>
        Get<BoardsView>(api, BoardRoutes.Root, cancellationToken);

    /// <inheritdoc />
    public Task<Result<BoardsView>> GetBoard(Uri api, string board, CancellationToken cancellationToken) =>
        Get<BoardsView>(api, BoardRoutes.One(board), cancellationToken);

    /// <inheritdoc />
    public Task<Result<FocusRexResult>> FocusRex(Uri api, string block, CancellationToken cancellationToken) =>
        Call<FocusRexResult>(api, HttpMethod.Post, BoardRoutes.RexFocus, cancellationToken, new CallOptions(Content: AwJson.Serialize(new FocusRexBody(block), Json)));

    /// <inheritdoc />
    public Task<Result<SyncRexWallResult>> SyncRexWall(Uri api, string board, bool rebuild, CancellationToken cancellationToken) =>
        Call<SyncRexWallResult>(api, HttpMethod.Post, BoardRoutes.Wall(board), cancellationToken, new CallOptions(Content: AwJson.Serialize(new SyncRexWallBody(board, rebuild), Json)));
}
