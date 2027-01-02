using System.Text.Json.Serialization;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Host.Endpoints;

namespace Aw.Sindri.Host;

/// <summary>The JSON types of boards (the work team). A new one of this area goes here (issue 5664); SindriJson lists the context.</summary>
[JsonSerializable(typeof(ItemOpenRequestedPublic))]
// Linear project-backed board sync (#5524)
[JsonSerializable(typeof(Features.Boards.SyncBoardLinearRequest))]
[JsonSerializable(typeof(Features.Boards.SetBoardAssigneeRequest))]
[JsonSerializable(typeof(Features.Boards.SyncBoardLinearResponse))]
[JsonSerializable(typeof(Features.MintGatewayToken.MintGatewayTokenRequest))]
[JsonSerializable(typeof(Features.MintGatewayToken.MintGatewayTokenResponse))]
[JsonSerializable(typeof(GatewayTokenMinted))]
// Open in Rex (D6), Rex Wall sync (PR 12), column bindings (#5248, #5524, #5567) and babysitter allowlist (PR 6)
[JsonSerializable(typeof(Features.FocusRexSession.FocusRexSessionRequest))]
[JsonSerializable(typeof(Features.FocusRexSession.FocusRexSessionResponse))]
[JsonSerializable(typeof(RexFocusAttempted))]
[JsonSerializable(typeof(Features.BindAgent.BindAgentRequest))]
[JsonSerializable(typeof(Features.BindAgent.BindAgentResponse))]
[JsonSerializable(typeof(Features.Boards.SyncRexWallRequest))]
[JsonSerializable(typeof(BoardEndpoints.SyncRexWallBody))]
[JsonSerializable(typeof(Features.Boards.SyncRexWallResponse))]
[JsonSerializable(typeof(Features.Boards.RestoreRexWallRequest))]
[JsonSerializable(typeof(Features.Boards.RestoreRexWallResponse))]
[JsonSerializable(typeof(RexWallSynced))]
[JsonSerializable(typeof(RexWallMove))]
[JsonSerializable(typeof(BoardBindingSaved))]
[JsonSerializable(typeof(BoardBindingStateSet))]
[JsonSerializable(typeof(BoardSettingsUpdated))]
[JsonSerializable(typeof(BoardAssigneeSet))]
[JsonSerializable(typeof(BoardAssigneeSynced))]
[JsonSerializable(typeof(BoardBindingDispatched))]
[JsonSerializable(typeof(BoardBindingSettled))]
[JsonSerializable(typeof(Core.CardContracts.BoardCardReplyRow))]
[JsonSerializable(typeof(Core.CardContracts.BoardRow))]
[JsonSerializable(typeof(Core.CardContracts.BoardCardRow))]
[JsonSerializable(typeof(Core.CardContracts.SessionLinkRow))]
[JsonSerializable(typeof(Core.CardContracts.WorktreeRow))]
[JsonSerializable(typeof(Core.CardContracts.BoardCardHistoryRow))]
[JsonSerializable(typeof(Core.CardContracts.BoardCardDetail))]
[JsonSerializable(typeof(Core.CardContracts.BoardBindingRow))]
[JsonSerializable(typeof(Core.SkillCatalog.InstalledSkill))]
[JsonSerializable(typeof(BoardBindingFilter))]
[JsonSerializable(typeof(BoardBabysitterSettings))]
[JsonSerializable(typeof(Features.Boards.ListBoardBindingsRequest))]
[JsonSerializable(typeof(Features.Boards.ListColumnSkillsRequest))]
[JsonSerializable(typeof(Features.Boards.ListColumnSkillsResponse))]
[JsonSerializable(typeof(Features.Boards.ListBoardBindingsResponse))]
[JsonSerializable(typeof(Features.Boards.SaveBoardBindingRequest))]
[JsonSerializable(typeof(Features.Boards.SetBoardBindingStateRequest))]
[JsonSerializable(typeof(Features.Boards.SetBoardSettingsRequest))]
[JsonSerializable(typeof(Features.Boards.BoardBindingResponse))]
[JsonSerializable(typeof(Features.Boards.BoardSettingsResponse))]
[JsonSerializable(typeof(BoardEndpoints.SaveBoardBindingBody))]
[JsonSerializable(typeof(BoardEndpoints.SetBoardBindingStateBody))]
[JsonSerializable(typeof(BoardEndpoints.SetBoardSettingsBody))]
[JsonSerializable(typeof(BoardArchived))]
[JsonSerializable(typeof(Features.Boards.ArchiveBoardRequest))]
[JsonSerializable(typeof(Features.Boards.ArchiveBoardResponse))]
[JsonSerializable(typeof(BoardEndpoints.ArchiveBoardBody))]
[JsonSerializable(typeof(BoardEndpoints.EnableProofGateBody))]
[JsonSerializable(typeof(Features.Boards.EnableBoardProofGateRequest))]
[JsonSerializable(typeof(Features.Boards.EnableBoardProofGateResponse))]
[JsonSerializable(typeof(Features.Banners.BannersResponse)), JsonSerializable(typeof(Features.Banners.SetBannersRequest))]   // #3026: the banner switch
// a board's numbers (issue 4912)
[JsonSerializable(typeof(Features.Boards.GetBoardNumbersRequest))]
[JsonSerializable(typeof(Features.Boards.GetBoardNumbersResponse))]
[JsonSerializable(typeof(Core.Boards.BoardRunContinued))]
// a board's and Reviews' offer to read a repo's pull requests
[JsonSerializable(typeof(Features.ReadPullRequests.ReadPullRequestsRequest)), JsonSerializable(typeof(Features.ReadPullRequests.ReadPullRequestsResponse))]
[JsonSerializable(typeof(Features.Boards.GetCardMergeResponse))]
[JsonSerializable(typeof(BoardCardProofRecorded)), JsonSerializable(typeof(Core.Boards.BoardNumberCommand))]
[JsonSerializable(typeof(BoardCardMerged)), JsonSerializable(typeof(BoardCardMergeUnanswered))]   // a merge from a card, kept (issue 6029)
// work seam B: the merge permission and step
[JsonSerializable(typeof(Features.Boards.SetBoardMergePermissionRequest))]
[JsonSerializable(typeof(Features.Boards.SetBoardMergePermissionResponse))]
[JsonSerializable(typeof(Features.Boards.SetCardMergePermissionRequest))]
[JsonSerializable(typeof(Features.Boards.SetCardMergePermissionResponse))]
[JsonSerializable(typeof(Features.Boards.MergeCardRequest))]
[JsonSerializable(typeof(Features.Boards.MergeCardResponse))]
[JsonSerializable(typeof(MergeEndpoints.BoardMergePermissionBody))]
[JsonSerializable(typeof(Core.Boards.MergeReason))]
// work W9: the card's Mate passes on an answer
[JsonSerializable(typeof(Features.Boards.AnswerForOwnerRequest)), JsonSerializable(typeof(Features.Boards.AnswerForOwnerResponse))]
// work seam C: shared boards
[JsonSerializable(typeof(Features.Boards.ListBoardDefinitionsRequest))]
[JsonSerializable(typeof(Features.Boards.ListBoardDefinitionsResponse))]
[JsonSerializable(typeof(Features.Boards.ApplyBoardDefinitionRequest))]
[JsonSerializable(typeof(Features.Boards.ApplyBoardDefinitionResponse))]
[JsonSerializable(typeof(BoardDefinitionEndpoints.ApplyBoardDefinitionBody))]
[JsonSerializable(typeof(Features.LinearIssues.GetLiveLinearProjectRequest))]   // the live project read (#5489)
[JsonSerializable(typeof(Mcp.McpRepoList))]   // repo_list (#6102)
[JsonSerializable(typeof(CanvasPublished)), JsonSerializable(typeof(CanvasRemoved))]   // pages an agent shows (W39, #6098)
[JsonSerializable(typeof(Features.Boards.FinishColumnSkillRequest)), JsonSerializable(typeof(Features.Boards.FinishColumnSkillResponse))]
// the owner's standing instructions (#6089)
[JsonSerializable(typeof(Features.Instructions.SetStandingInstructionsRequest))]
[JsonSerializable(typeof(Features.Instructions.SetStandingInstructionsResponse))]
[JsonSerializable(typeof(Features.Instructions.GetStandingInstructionsResponse))]
// card agents asking the home Mate (#6109)
[JsonSerializable(typeof(Features.Mate.MateAskView))]
[JsonSerializable(typeof(Features.Mate.MateAskView[]))]
[JsonSerializable(typeof(MateEndpoints.AskMateBody))]
[JsonSerializable(typeof(MateEndpoints.AnswerMateAskBody))]
// the proof of a repair (issue 7049)
[JsonSerializable(typeof(Features.Boards.FixProofs.FreezeProofCheckRequest))]
[JsonSerializable(typeof(Features.Boards.FixProofs.FreezeProofCheckResponse))]
[JsonSerializable(typeof(Features.Boards.GetBoardOutcomesRequest))]
[JsonSerializable(typeof(Features.Boards.GetBoardOutcomesResponse))]
[JsonSerializable(typeof(Features.Boards.BoardProofStatus))]
[JsonSerializable(typeof(BoardCardProofPolicySet)), JsonSerializable(typeof(BoardCardProofBaselineAccepted))]
[JsonSerializable(typeof(Features.Boards.FixProofs.SetCardProofPolicyRequest)), JsonSerializable(typeof(Features.Boards.FixProofs.SetCardProofPolicyResponse))]
[JsonSerializable(typeof(Features.Boards.FixProofs.AcceptProofBaselineRequest))]
[JsonSerializable(typeof(Features.Boards.FixProofs.AcceptProofBaselineResponse))]
[JsonSerializable(typeof(FixProofEndpoints.AcceptProofBaselineBody))]
[JsonSerializable(typeof(Features.Boards.FixProofs.RunBoardProofRequest))]
[JsonSerializable(typeof(Features.Boards.FixProofs.IngestProofPackRequest))]
[JsonSerializable(typeof(Features.Boards.FixProofs.ProveFixRequest))]
[JsonSerializable(typeof(Features.Boards.FixProofs.ProveFixResult))]
[JsonSerializable(typeof(Features.Boards.FixProofs.GetFixProofRequest))]
[JsonSerializable(typeof(Features.Boards.FixProofs.GetFixProofResponse))]
[JsonSerializable(typeof(Features.Boards.FixProofs.GetProofPictureRequest))]
[JsonSerializable(typeof(Features.Boards.FixProofs.GetProofPictureResponse))]
// the agents of the Add card form (issue 7014)
[JsonSerializable(typeof(Features.Boards.ListBoardAgentsRequest)), JsonSerializable(typeof(Features.Boards.ListBoardAgentsResponse))]
// every agent with its models (issue 5696)
[JsonSerializable(typeof(Features.Boards.ListAgentChoicesRequest)), JsonSerializable(typeof(Features.Boards.ListAgentChoicesResponse))]
// #6742: post one finding
[JsonSerializable(typeof(Features.PostReviewFinding.PostReviewFindingRequest))]
[JsonSerializable(typeof(Features.PostReviewFinding.PostReviewFindingResponse))]
[JsonSerializable(typeof(ReviewFindingBody))]
// native PR review submission (D4)
[JsonSerializable(typeof(Features.SubmitPullReview.SubmitPullReviewRequest))]
[JsonSerializable(typeof(Features.SubmitPullReview.SubmitPullReviewResponse))]
[JsonSerializable(typeof(SubmitPullReviewBody))]
[JsonSerializable(typeof(ReviewSubmitted))]
// workshop_* MCP tools (S11)
[JsonSerializable(typeof(Aw.Workshop.Core.WorkshopMapSnapshot))]
[JsonSerializable(typeof(Aw.Workshop.Core.WorkshopEvidenceResult))]
[JsonSerializable(typeof(Aw.Workshop.Core.WorkshopCapsuleResult))]
[JsonSerializable(typeof(Aw.Workshop.Core.WorkshopCompareSnapshot))]
[JsonSerializable(typeof(Aw.Workshop.Core.WorkshopRunOperation))]
internal sealed partial class SindriBoardsJsonContext : JsonSerializerContext;
