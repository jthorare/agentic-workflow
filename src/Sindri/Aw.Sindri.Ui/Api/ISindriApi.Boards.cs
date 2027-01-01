using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.Api;

/// <summary>The board calls (<see cref="ISindriApi"/>, continued; boards spec D14, D6).</summary>
internal partial interface ISindriApi
{
    /// <summary>GET /sindri/boards.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Every board, the API's refusal, or SND-UI-002/003.</returns>
    public Task<Result<BoardsView>> ListBoards(Uri api, CancellationToken cancellationToken);

    /// <summary>GET /sindri/boards/{board}.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="board">The board's id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The board with its cards and open-PR radar, the API's refusal, or SND-UI-002/003.</returns>
    public Task<Result<BoardsView>> GetBoard(Uri api, string board, CancellationToken cancellationToken);

    /// <summary>GET /sindri/boards/{board}?finished=N: one board with up to <paramref name="finished"/> of its finished cards.</summary>
    /// <param name="api">The API's base URL.</param>
    /// <param name="board">The board's id.</param>
    /// <param name="finished">How many finished cards to send.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The board, or SND-UI-002/003.</returns>
    public Task<Result<BoardsView>> GetBoard(Uri api, string board, int finished, CancellationToken cancellationToken);

    /// <summary>POST /sindri/rex/focus: asks the Rex app to bring one block forward. Sent once.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="block">The Rex block.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The block and its session, the API's refusal (SND-BOARD-005 when Rex can't), or SND-UI-002/003.</returns>
    public Task<Result<FocusRexResult>> FocusRex(Uri api, string block, CancellationToken cancellationToken);

    /// <summary>POST /sindri/rex/focus: opens (or focuses) a Rex session attached to a live Sindri session.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="session">The live session ref ('provider/id' or owned launch session id).</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The opened Rex block and session, the API's refusal (SND-BOARD-005 when Rex can't), or SND-UI-002/003.</returns>
    public Task<Result<FocusRexResult>> FocusRexSession(Uri api, string session, CancellationToken cancellationToken);

    /// <summary>GET /sindri/mate: where the Centralized Mate stands. Reads only; it starts nothing.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The Mate's state, the API's refusal, or SND-UI-002/003.</returns>
    public Task<Result<MateStatusView>> GetMate(Uri api, CancellationToken cancellationToken);

    /// <summary>POST /sindri/mate/restart?onlyIfStopped=true: starts the Centralized Mate; one that is there is left alone and answered as it stands. Sent once.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The Mate's state, the API's refusal (SND-MATE-002/003), or SND-UI-002/003.</returns>
    public Task<Result<MateStatusView>> StartMate(Uri api, CancellationToken cancellationToken);

    /// <summary>POST /sindri/mate/restart: starts the Centralized Mate, or replaces the one that runs. Sent once.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The Mate's state, the API's refusal (SND-MATE-002/003), or SND-UI-002/003.</returns>
    public Task<Result<MateStatusView>> RestartMate(Uri api, CancellationToken cancellationToken);

    /// <summary>POST /sindri/mate/restart[?fresh=true]: starts or replaces the Centralized Mate, starting a new conversation when <paramref name="fresh"/> is true. Sent once.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="fresh">True to start a fresh conversation instead of resuming the previous one.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The Mate's state, the API's refusal (SND-MATE-002/003), or SND-UI-002/003.</returns>
    public Task<Result<MateStatusView>> RestartMate(Uri api, bool fresh, CancellationToken cancellationToken);

    /// <summary>POST /sindri/mate/switch: lets another agent or model go on as the Centralized Mate (issue 5696). Sent once.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="body">The agent and optional model or effort.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The Mate's state, the API's refusal (SND-WAKE-009/010/015, SND-MATE-002, SND-AUTH-002), or SND-UI-002/003.</returns>
    public Task<Result<MateStatusView>> SwitchMate(Uri api, SwitchMateBody body, CancellationToken cancellationToken);

    /// <summary>POST /sindri/boards/{board}/wall: syncs the board's live panes horizontally into a Rex Wall session.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="board">The board id.</param>
    /// <param name="rebuild">True to kill and recreate an existing wall session.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The sync outcome (with optional partial-sync SND-BOARD-006 warning) or an error.</returns>
    public Task<Result<SyncRexWallResult>> SyncRexWall(Uri api, string board, bool rebuild, CancellationToken cancellationToken);

    /// <summary>POST /sindri/boards/{board}/wall/restore (issue 5537): puts the windows the board's Rex Wall moved back into the Rex sessions they came from.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="board">The board id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The blocks that came back and the ones that could not, or an error.</returns>
    public Task<Result<RestoreRexWallResult>> RestoreRexWall(Uri api, string board, CancellationToken cancellationToken);

    /// <summary>POST /sindri/boards: creates a board.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="body">The board fields (name, optional repo, optional project key, optional columns).</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The created board or an error.</returns>
    public Task<Result<BoardCreatedResult>> CreateBoard(Uri api, CreateBoardBody body, CancellationToken cancellationToken);

    /// <summary>POST /sindri/boards/{board}/assignee: the owner connects a manual board to their Linear assignments and syncs it.</summary>
    /// <param name="api">The control plane.</param>
    /// <param name="board">The board id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The counts, the API's refusal, or SND-UI-002/003.</returns>
    public Task<Result<SyncBoardLinearResult>> AssignBoard(Uri api, string board, CancellationToken cancellationToken);

    /// <summary>POST /sindri/boards/{board}/sync-linear: pulls issues from the board's linked Linear project.</summary>
    /// <param name="api">The control plane.</param>
    /// <param name="board">The board id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The counts, the API's refusal, or SND-UI-002/003.</returns>
    public Task<Result<SyncBoardLinearResult>> SyncBoardLinear(Uri api, string board, CancellationToken cancellationToken);

    /// <summary>POST /sindri/board-cards: adds or upserts a card on a board.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="body">The card fields (board, title, optional column, local key, and primary PR).</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The created or updated card or an error.</returns>
    public Task<Result<BoardCardChangedResult>> AddBoardCard(Uri api, AddBoardCardBody body, CancellationToken cancellationToken);

    /// <summary>POST /sindri/board-cards/move: moves a card to another column.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="card">The card's id.</param>
    /// <param name="column">The target column name.</param>
    /// <param name="version">The card's version, or null.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The updated card or an error.</returns>
    public Task<Result<BoardCardChangedResult>> MoveBoardCard(Uri api, string card, string column, long? version, CancellationToken cancellationToken);

    /// <summary>GET /sindri/board-cards/{card}: the card's replies and where the next one goes.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="card">The card's id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The replies or an error.</returns>
    public Task<Result<CardReplyDetailView>> GetCardReplies(Uri api, string card, CancellationToken cancellationToken);

    /// <summary>POST /sindri/boards/cards/{card}/reply: sends one reply.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="card">The card's id.</param>
    /// <param name="body">The reply.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The outcome or an error.</returns>
    public Task<Result<CardReplyResult>> ReplyToCard(Uri api, string card, CardReplyBody body, CancellationToken cancellationToken);

    /// <summary>POST /sindri/boards/cards/{card}/reply/release: frees an uncertain send.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="card">The card's id.</param>
    /// <param name="body">The outstanding reply.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The outcome or an error.</returns>
    public Task<Result<CardReplyResult>> ReleaseCardReply(Uri api, string card, CardReplyReleaseBody body, CancellationToken cancellationToken);

    /// <summary>POST /sindri/agents/wake: gives a text to the agent of a card, which Sindri wakes or starts.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="body">The text with its own id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The outcome or an error.</returns>
    public Task<Result<CardWakeResult>> WakeCardAgent(Uri api, CardWakeBody body, CancellationToken cancellationToken);

    /// <summary>GET /sindri/agents/ended-together: the newest agents that ended together and can come back (issue 7063).</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The agents or an error.</returns>
    public Task<Result<EndedAgentsView>> EndedAgents(Uri api, CancellationToken cancellationToken);

    /// <summary>POST /sindri/agents/bring-back: brings back those that were at work.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="body">Which agents, by their time.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The cards or an error.</returns>
    public Task<Result<BringAgentsBackResult>> BringAgentsBack(Uri api, BringAgentsBackBody body, CancellationToken cancellationToken);

    /// <summary>What a press on a card's Merge would merge now.</summary>
    public Task<Result<CardMergeView>> GetCardMerge(Uri api, string card, CancellationToken cancellationToken);

    /// <summary>The owner's press on Merge.</summary>
    public Task<Result<CardMergeResult>> MergeBoardCard(Uri api, CardMergeBody body, CancellationToken cancellationToken);

    /// <summary>POST /sindri/attachments: keeps a picture where the agent of a card can read it.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="card">The card's id.</param>
    /// <param name="png">The PNG file, at most 20 MB.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Where it is kept or an error.</returns>
    public Task<Result<CardPictureKeptView>> KeepCardPicture(Uri api, string card, byte[] png, CancellationToken cancellationToken);

    /// <summary>POST /sindri/agents/wake/cancel: takes back a reply that still waits.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="body">The reply's id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The outcome or an error.</returns>
    public Task<Result<CardWakeCancelResult>> CancelCardWake(Uri api, CardWakeCancelBody body, CancellationToken cancellationToken);

    /// <summary>POST /sindri/board-cards/hands-off: sets a card's hands-off flag.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="card">The card's id.</param>
    /// <param name="on">Whether hands-off is on.</param>
    /// <param name="version">The card's version, or null.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The updated card or an error.</returns>
    public Task<Result<BoardCardChangedResult>> SetBoardCardHandsOff(Uri api, string card, bool on, long? version, CancellationToken cancellationToken);

    /// <summary>POST /sindri/board-cards/details: saves a card's notes, priority, due date and labels.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="body">The card and the fields that changed.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The updated card or an error.</returns>
    public Task<Result<BoardCardChangedResult>> SetBoardCardDetails(Uri api, SetBoardCardDetailsBody body, CancellationToken cancellationToken);

    /// <summary>POST /sindri/board-cards/archive: removes a card from its board, or restores it.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="card">The card's id.</param>
    /// <param name="archived">True to remove it, false to restore it.</param>
    /// <param name="version">The card's version, or null.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The updated card or an error.</returns>
    public Task<Result<BoardCardChangedResult>> SetBoardCardArchived(Uri api, string card, bool archived, long? version, CancellationToken cancellationToken);

    /// <summary>GET /sindri/boards/{board}/bindings: reads a board's auto-move flag and column-to-workflow bindings.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="board">The board's id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The board's settings and bindings or an error.</returns>
    public Task<Result<BoardBindingsListView>> ListBoardBindings(Uri api, string board, CancellationToken cancellationToken);

    /// <summary>GET /sindri/boards/{board}/skills: the installed skills a column can be given.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="board">The board's id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The names or an error.</returns>
    public Task<Result<ColumnSkillChoicesView>> ColumnSkills(Uri api, string board, CancellationToken cancellationToken);

    /// <summary>GET /sindri/boards/{board}/agents: the agents a new card of the board can start with.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="board">The board's id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The agents or an error.</returns>
    public Task<Result<BoardAgentsView>> ListBoardAgents(Uri api, string board, CancellationToken cancellationToken);

    /// <summary>POST /sindri/boards/{board}/bindings: saves or updates a column-to-workflow binding.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="board">The board's id.</param>
    /// <param name="body">The binding definition.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The saved binding or an error.</returns>
    public Task<Result<BoardBindingResult>> SaveBoardBinding(Uri api, string board, SaveBoardBindingBody body, CancellationToken cancellationToken);

    /// <summary>POST /sindri/boards/{board}/bindings/{binding}/state: pauses, resumes or disables a binding.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="board">The board's id.</param>
    /// <param name="binding">The binding's id.</param>
    /// <param name="body">Desired paused and disabled state.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The updated binding or an error.</returns>
    public Task<Result<BoardBindingResult>> SetBoardBindingState(Uri api, string board, string binding, SetBoardBindingStateBody body, CancellationToken cancellationToken);

    /// <summary>POST /sindri/boards/{board}/settings: updates a board's auto-move setting.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="board">The board's id.</param>
    /// <param name="autoMove">Whether bound workflows may automatically move cards on success.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The updated board row or an error.</returns>
    public Task<Result<BoardSettingsResult>> SetBoardSettings(Uri api, string board, bool autoMove, CancellationToken cancellationToken);

    /// <summary>POST /sindri/boards/{board}/archive: archives (hides from active views and stops automation) or restores a board.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="board">The board's id.</param>
    /// <param name="archived">True to archive; false to restore.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The updated board row or an error.</returns>
    public Task<Result<ArchiveBoardResult>> ArchiveBoard(Uri api, string board, bool archived, CancellationToken cancellationToken);

    /// <summary>POST /sindri/board-cards/link: links a card to a reference.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="body">The card, the kind and the reference.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The card as written, a refusal as served, or SND-UI-002/003.</returns>
    public Task<Result<BoardCardChangedResult>> LinkBoardCard(Uri api, LinkBoardCardBody body, CancellationToken cancellationToken);
}
