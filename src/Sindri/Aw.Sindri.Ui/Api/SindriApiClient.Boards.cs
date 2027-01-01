using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Ui.Api.Boards;

using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Api;

/// <summary>The board calls (<see cref="SindriApiClient"/>, continued). Open in Rex is sent once.</summary>
internal sealed partial class SindriApiClient
{
    /// <inheritdoc />
    public Task<Result<BoardsView>> ListBoards(Uri api, CancellationToken cancellationToken) =>
        Get<BoardsView>(api, BoardRoutes.Root, cancellationToken, view: true);

    /// <inheritdoc />
    public Task<Result<BoardsView>> GetBoard(Uri api, string board, CancellationToken cancellationToken) =>
        Get<BoardsView>(api, BoardRoutes.One(board), cancellationToken, view: true);

    /// <inheritdoc />
    public Task<Result<BoardsView>> GetBoard(Uri api, string board, int finished, CancellationToken cancellationToken) =>
        Get<BoardsView>(api, BoardRoutes.One(board) + string.Create(System.Globalization.CultureInfo.InvariantCulture, $"?finished={finished}"), cancellationToken, view: true);

    /// <inheritdoc />
    public Task<Result<FocusRexResult>> FocusRex(Uri api, string block, CancellationToken cancellationToken) =>
        Call<FocusRexResult>(api, HttpMethod.Post, BoardRoutes.RexFocus, cancellationToken, new CallOptions(Content: AwJson.Serialize(new FocusRexBody(Block: block), Json)));

    /// <inheritdoc />
    public Task<Result<FocusRexResult>> FocusRexSession(Uri api, string session, CancellationToken cancellationToken) =>
        Call<FocusRexResult>(api, HttpMethod.Post, BoardRoutes.RexFocus, cancellationToken, new CallOptions(Content: AwJson.Serialize(new FocusRexBody(Session: session), Json)));

    /// <inheritdoc />
    public Task<Result<MateStatusView>> GetMate(Uri api, CancellationToken cancellationToken) =>
        Call<MateStatusView>(api, HttpMethod.Get, BoardRoutes.Mate, cancellationToken);

    /// <inheritdoc />
    public Task<Result<MateStatusView>> StartMate(Uri api, CancellationToken cancellationToken) =>
        Call<MateStatusView>(api, HttpMethod.Post, BoardRoutes.MateRestart + "?onlyIfStopped=true", cancellationToken, new CallOptions());

    /// <inheritdoc />
    public Task<Result<MateStatusView>> RestartMate(Uri api, CancellationToken cancellationToken) =>
        RestartMate(api, fresh: false, cancellationToken);

    /// <inheritdoc />
    public Task<Result<MateStatusView>> RestartMate(Uri api, bool fresh, CancellationToken cancellationToken) =>
        Call<MateStatusView>(api, HttpMethod.Post, BoardRoutes.MateRestart + (fresh ? "?fresh=true" : string.Empty), cancellationToken, new CallOptions());

    /// <inheritdoc />
    public Task<Result<MateStatusView>> SwitchMate(Uri api, SwitchMateBody body, CancellationToken cancellationToken) =>
        Call<MateStatusView>(api, HttpMethod.Post, BoardRoutes.MateSwitch, cancellationToken, new CallOptions(Content: AwJson.Serialize(body, Json)));

    /// <inheritdoc />
    public Task<Result<RestoreRexWallResult>> RestoreRexWall(Uri api, string board, CancellationToken cancellationToken) =>
        Call<RestoreRexWallResult>(api, HttpMethod.Post, BoardRoutes.WallRestore(board), cancellationToken);

    public Task<Result<SyncRexWallResult>> SyncRexWall(Uri api, string board, bool rebuild, CancellationToken cancellationToken) =>
        Call<SyncRexWallResult>(api, HttpMethod.Post, BoardRoutes.Wall(board), cancellationToken, new CallOptions(Content: AwJson.Serialize(new SyncRexWallBody(board, rebuild), Json)));

    /// <inheritdoc />
    public Task<Result<BoardCreatedResult>> CreateBoard(Uri api, CreateBoardBody body, CancellationToken cancellationToken) =>
        Call<BoardCreatedResult>(api, HttpMethod.Post, BoardRoutes.Root, cancellationToken, new CallOptions(Content: AwJson.Serialize(Body(body), Json)));

    /// <inheritdoc />
    public Task<Result<SyncBoardLinearResult>> AssignBoard(Uri api, string board, CancellationToken cancellationToken) =>
        Call<SyncBoardLinearResult>(api, HttpMethod.Post, BoardRoutes.Assignee(board), cancellationToken, new CallOptions());

    // the picker's "Assigned to me" choice travels as a flag, never as a project key
    private static CreateBoardBody Body(CreateBoardBody body) =>
        string.Equals(body.ProjectKey, BoardProjectChoice.AssignedKey, StringComparison.Ordinal)
            ? body with { ProjectKey = null, AssignedToMe = true }
            : body;

    public Task<Result<SyncBoardLinearResult>> SyncBoardLinear(Uri api, string board, CancellationToken cancellationToken) =>
        Call<SyncBoardLinearResult>(api, HttpMethod.Post, BoardRoutes.SyncLinear(board), cancellationToken, new CallOptions());

    /// <inheritdoc />
    public Task<Result<BoardCardChangedResult>> AddBoardCard(Uri api, AddBoardCardBody body, CancellationToken cancellationToken) =>
        Call<BoardCardChangedResult>(api, HttpMethod.Post, BoardRoutes.Cards, cancellationToken, new CallOptions(Content: AwJson.Serialize(body, Json)));

    /// <inheritdoc />
    public Task<Result<BoardCardChangedResult>> MoveBoardCard(Uri api, string card, string column, long? version, CancellationToken cancellationToken) =>
        Call<BoardCardChangedResult>(api, HttpMethod.Post, BoardRoutes.CardMove, cancellationToken, new CallOptions(Content: AwJson.Serialize(new MoveBoardCardBody(card, column, version), Json)));

    /// <inheritdoc />
    public Task<Result<CardReplyDetailView>> GetCardReplies(Uri api, string card, CancellationToken cancellationToken) =>
        Get<CardReplyDetailView>(api, BoardRoutes.CardDetail(card), cancellationToken, view: true);

    /// <inheritdoc />
    public Task<Result<CardReplyResult>> ReplyToCard(Uri api, string card, CardReplyBody body, CancellationToken cancellationToken) =>
        Call<CardReplyResult>(api, HttpMethod.Post, BoardRoutes.CardReply(card), cancellationToken, new CallOptions(Content: AwJson.Serialize(body, Json)));

    /// <inheritdoc />
    public Task<Result<CardReplyResult>> ReleaseCardReply(Uri api, string card, CardReplyReleaseBody body, CancellationToken cancellationToken) =>
        Call<CardReplyResult>(api, HttpMethod.Post, BoardRoutes.CardReply(card) + "/release", cancellationToken, new CallOptions(Content: AwJson.Serialize(body, Json)));

    /// <inheritdoc />
    public Task<Result<CardWakeResult>> WakeCardAgent(Uri api, CardWakeBody body, CancellationToken cancellationToken) =>
        Call<CardWakeResult>(api, HttpMethod.Post, BoardRoutes.Wake, cancellationToken, new CallOptions(Content: AwJson.Serialize(body, Json)));

    /// <inheritdoc />
    public Task<Result<EndedAgentsView>> EndedAgents(Uri api, CancellationToken cancellationToken) =>
        Call<EndedAgentsView>(api, HttpMethod.Get, BoardRoutes.EndedTogether, cancellationToken);

    /// <inheritdoc />
    public Task<Result<BringAgentsBackResult>> BringAgentsBack(Uri api, BringAgentsBackBody body, CancellationToken cancellationToken) =>
        Call<BringAgentsBackResult>(api, HttpMethod.Post, BoardRoutes.BringBack, cancellationToken, new CallOptions(Content: AwJson.Serialize(body, Json)));

    /// <inheritdoc />
    public Task<Result<CardMergeView>> GetCardMerge(Uri api, string card, CancellationToken cancellationToken) =>
        Call<CardMergeView>(api, HttpMethod.Get, BoardRoutes.CardMergeLook(card), cancellationToken);

    /// <inheritdoc />
    public Task<Result<CardMergeResult>> MergeBoardCard(Uri api, CardMergeBody body, CancellationToken cancellationToken) =>
        Call<CardMergeResult>(api, HttpMethod.Post, BoardRoutes.CardMerge, cancellationToken, new CallOptions(Content: AwJson.Serialize(body, Json)));

    /// <inheritdoc />
    public Task<Result<CardPictureKeptView>> KeepCardPicture(Uri api, string card, byte[] png, CancellationToken cancellationToken) =>
        Call<CardPictureKeptView>(api, HttpMethod.Post, BoardRoutes.Attachments, cancellationToken, new CallOptions(Content: AwJson.Serialize(new KeepCardPictureBody(card, "page.png", png), Json)));

    /// <inheritdoc />
    public Task<Result<CardWakeCancelResult>> CancelCardWake(Uri api, CardWakeCancelBody body, CancellationToken cancellationToken) =>
        Call<CardWakeCancelResult>(api, HttpMethod.Post, BoardRoutes.WakeCancel, cancellationToken, new CallOptions(Content: AwJson.Serialize(body, Json)));

    /// <inheritdoc />
    public Task<Result<BoardCardChangedResult>> SetBoardCardHandsOff(Uri api, string card, bool on, long? version, CancellationToken cancellationToken) =>
        Call<BoardCardChangedResult>(api, HttpMethod.Post, BoardRoutes.CardHandsOff, cancellationToken, new CallOptions(Content: AwJson.Serialize(new SetBoardCardHandsOffBody(card, on, version), Json)));

    /// <inheritdoc />
    public Task<Result<BoardCardChangedResult>> SetBoardCardDetails(Uri api, SetBoardCardDetailsBody body, CancellationToken cancellationToken) =>
        Call<BoardCardChangedResult>(api, HttpMethod.Post, BoardRoutes.CardDetails, cancellationToken, new CallOptions(Content: AwJson.Serialize(body, Json)));

    /// <inheritdoc />
    public Task<Result<BoardCardChangedResult>> LinkBoardCard(Uri api, LinkBoardCardBody body, CancellationToken cancellationToken) =>
        Call<BoardCardChangedResult>(api, HttpMethod.Post, BoardRoutes.CardLink, cancellationToken, new CallOptions(Content: AwJson.Serialize(body, Json)));

    /// <inheritdoc />
    public Task<Result<BoardCardChangedResult>> SetBoardCardArchived(Uri api, string card, bool archived, long? version, CancellationToken cancellationToken) =>
        Call<BoardCardChangedResult>(api, HttpMethod.Post, BoardRoutes.CardArchive, cancellationToken, new CallOptions(Content: AwJson.Serialize(new SetBoardCardArchivedBody(card, archived, version), Json)));

    /// <inheritdoc />
    public Task<Result<BoardBindingsListView>> ListBoardBindings(Uri api, string board, CancellationToken cancellationToken) =>
        Get<BoardBindingsListView>(api, BoardRoutes.Bindings(board), cancellationToken, view: true);

    /// <inheritdoc />
    public Task<Result<ColumnSkillChoicesView>> ColumnSkills(Uri api, string board, CancellationToken cancellationToken) =>
        Get<ColumnSkillChoicesView>(api, BoardRoutes.Skills(board), cancellationToken);

    public Task<Result<BoardAgentsView>> ListBoardAgents(Uri api, string board, CancellationToken cancellationToken) =>
        Get<BoardAgentsView>(api, BoardRoutes.Agents(board), cancellationToken, view: true);

    /// <inheritdoc />
    public Task<Result<BoardBindingResult>> SaveBoardBinding(Uri api, string board, SaveBoardBindingBody body, CancellationToken cancellationToken) =>
        Call<BoardBindingResult>(api, HttpMethod.Post, BoardRoutes.Bindings(board), cancellationToken, new CallOptions(Content: AwJson.Serialize(body, Json)));

    /// <inheritdoc />
    public Task<Result<BoardBindingResult>> SetBoardBindingState(Uri api, string board, string binding, SetBoardBindingStateBody body, CancellationToken cancellationToken) =>
        Call<BoardBindingResult>(api, HttpMethod.Post, BoardRoutes.BindingState(board, binding), cancellationToken, new CallOptions(Content: AwJson.Serialize(body, Json)));

    /// <inheritdoc />
    public Task<Result<BoardSettingsResult>> SetBoardSettings(Uri api, string board, bool autoMove, CancellationToken cancellationToken) =>
        Call<BoardSettingsResult>(api, HttpMethod.Post, BoardRoutes.Settings(board), cancellationToken, new CallOptions(Content: AwJson.Serialize(new SetBoardSettingsBody(autoMove), Json)));

    /// <inheritdoc />
    public Task<Result<ArchiveBoardResult>> ArchiveBoard(Uri api, string board, bool archived, CancellationToken cancellationToken) =>
        Call<ArchiveBoardResult>(api, HttpMethod.Post, BoardRoutes.Archive(board), cancellationToken, new CallOptions(Content: AwJson.Serialize(new ArchiveBoardBody(archived), Json)));
}
