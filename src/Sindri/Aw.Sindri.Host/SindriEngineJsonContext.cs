using System.Text.Json.Serialization;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Features.ActivateWorkflow;
using Aw.Sindri.Features.AgentNodeControl;
using Aw.Sindri.Features.AnswerQuestion;
using Aw.Sindri.Features.ApplyWorkflowOps;
using Aw.Sindri.Features.ArmWorkflowTimer;
using Aw.Sindri.Features.CancelWorkflowRun;
using Aw.Sindri.Features.CompleteStep;
using Aw.Sindri.Features.CreateWorkflow;
using Aw.Sindri.Features.DeleteWorkflow;
using Aw.Sindri.Features.GetEndedSessionMessage;
using Aw.Sindri.Features.GetStepMessage;
using Aw.Sindri.Features.GetWorkflow;
using Aw.Sindri.Features.GetWorkflowRun;
using Aw.Sindri.Features.ListWorkflowBlocks;
using Aw.Sindri.Features.ListWorkflowRuns;
using Aw.Sindri.Features.ListWorkflows;
using Aw.Sindri.Features.PauseWorkflow;
using Aw.Sindri.Features.ReplaceWorkflow;
using Aw.Sindri.Features.RunWorkflow;
using Aw.Sindri.Features.SearchWorkflowDocs;
using Aw.Sindri.Features.ValidateWorkflow;
using Aw.Sindri.Host.Endpoints;
using ActivateWorkflowBody = Aw.Sindri.Contracts.Workflows.Http.ActivateWorkflowBody;
using AgentNodeBody = Aw.Sindri.Contracts.Workflows.Http.AgentNodeBody;
using AnswerQuestionBody = Aw.Sindri.Contracts.Home.Http.AnswerQuestionBody;
using ApplyWorkflowOpsBody = Aw.Sindri.Contracts.Workflows.Http.ApplyWorkflowOpsBody;
using ArmWorkflowTimerBody = Aw.Sindri.Contracts.Workflows.Http.ArmWorkflowTimerBody;
using CreateWorkflowBody = Aw.Sindri.Contracts.Workflows.Http.CreateWorkflowBody;
using ReplaceWorkflowBody = Aw.Sindri.Contracts.Workflows.Http.ReplaceWorkflowBody;
using RerunWorkflowRunBody = Aw.Sindri.Contracts.Workflows.Http.RerunWorkflowRunBody;
using RunWorkflowBody = Aw.Sindri.Contracts.Workflows.Http.RunWorkflowBody;
using TestWorkflowBody = Aw.Sindri.Contracts.Workflows.Http.TestWorkflowBody;
using ValidateWorkflowBody = Aw.Sindri.Contracts.Workflows.Http.ValidateWorkflowBody;

namespace Aw.Sindri.Host;

/// <summary>The JSON types of the workflow engine and everything else linux owns. A new one of this area goes here (issue 5664); SindriJson lists the context.</summary>
[JsonSerializable(typeof(CompleteStepRequest))]
[JsonSerializable(typeof(ListWorkflowBlocksResponse)), JsonSerializable(typeof(SearchWorkflowDocsResponse))]   // #2258 PR 8b: workflow_blocks and workflow_docs
// #2258 PR 8b: the workflow write bodies
[JsonSerializable(typeof(CreateWorkflowBody))]
[JsonSerializable(typeof(ApplyWorkflowOpsBody))]
[JsonSerializable(typeof(ReplaceWorkflowBody))]
[JsonSerializable(typeof(ValidateWorkflowBody))]
[JsonSerializable(typeof(ActivateWorkflowBody))]
[JsonSerializable(typeof(CreateWorkflowResponse))]
[JsonSerializable(typeof(ApplyWorkflowOpsResponse))]
[JsonSerializable(typeof(ReplaceWorkflowResponse))]
[JsonSerializable(typeof(ValidateWorkflowResponse))]
[JsonSerializable(typeof(ActivateWorkflowResponse))]
[JsonSerializable(typeof(PauseWorkflowResponse))]
[JsonSerializable(typeof(DeleteWorkflowResponse))]
// #2258 PR 8a: the workflow reads; GraphSpec and the node positions come with GetWorkflowResponse
[JsonSerializable(typeof(ListWorkflowsResponse))]
[JsonSerializable(typeof(GetWorkflowResponse))]
[JsonSerializable(typeof(ListWorkflowRunsResponse))]
[JsonSerializable(typeof(GetWorkflowRunResponse))]
[JsonSerializable(typeof(GetStepMessageResponse))]
[JsonSerializable(typeof(GetEndedSessionMessageResponse))]   // issue 7009: GET /sindri/sessions/{provider}/{id}/last-message
[JsonSerializable(typeof(ArmWorkflowTimerBody)), JsonSerializable(typeof(ArmWorkflowTimerRequest)), JsonSerializable(typeof(ArmWorkflowTimerResponse))]
[JsonSerializable(typeof(WorkflowNotifyPayload))]
[JsonSerializable(typeof(WorkflowNotesClearedPayload))]
[JsonSerializable(typeof(WorkflowNotesClearedPublic))]
[JsonSerializable(typeof(RunWorkflowBody))]
[JsonSerializable(typeof(RerunWorkflowRunBody))]
[JsonSerializable(typeof(Features.RerunWorkflowRun.RerunWorkflowRunResponse))]
[JsonSerializable(typeof(RunWorkflowResponse))]
[JsonSerializable(typeof(CancelWorkflowRunResponse))]
[JsonSerializable(typeof(Features.MarkWorkflowRunSeen.ClearNoticesRequest))]
[JsonSerializable(typeof(Features.MarkWorkflowRunSeen.ClearNoticesResponse))]
[JsonSerializable(typeof(Features.MarkWorkflowRunSeen.MarkWorkflowRunSeenResponse))]
[JsonSerializable(typeof(AgentNodeBody))]
[JsonSerializable(typeof(AgentNodeControlled))]
// Workflows page P0 (#3191): the test, pin, trigger-events and templates contracts
[JsonSerializable(typeof(TestWorkflowBody))]
[JsonSerializable(typeof(PinWorkflowOutputBody))]
[JsonSerializable(typeof(Features.TestWorkflow.TestWorkflowResponse))]
[JsonSerializable(typeof(Features.PinWorkflowOutput.PinWorkflowOutputResponse))]
[JsonSerializable(typeof(Features.PollConnections.ListTriggerEventsResponse))]
[JsonSerializable(typeof(Features.ListWorkflowTemplates.ListWorkflowTemplatesResponse))]
// issue 2823: the public forms of the workflow lifecycle, run and node events
[JsonSerializable(typeof(WorkflowChangedPublic)), JsonSerializable(typeof(WorkflowRunPublic)), JsonSerializable(typeof(WorkflowNodePublic))]
// agent-first PR 9: ask_owner and 'sindri answer'; issue 5251: Home decisions; issue 5252: exact-once workflow resume
[JsonSerializable(typeof(WorkflowQuestionPayload))]
[JsonSerializable(typeof(WorkflowAnsweredPayload))]
[JsonSerializable(typeof(WorkflowQuestionPublic))]
[JsonSerializable(typeof(WorkflowAnsweredPublic))]
[JsonSerializable(typeof(AnswerQuestionBody))]
[JsonSerializable(typeof(AnswerQuestionResponse))]
[JsonSerializable(typeof(ActOnDecisionBody))]
[JsonSerializable(typeof(Features.HomeDecisions.ActOnDecisionResponse))]
[JsonSerializable(typeof(WorkflowResumeIntentPayload))]
[JsonSerializable(typeof(WorkflowResumeStoppedPayload))]
[JsonSerializable(typeof(ResumeWorkflowBody))]
[JsonSerializable(typeof(Features.WorkflowResume.ResumeWorkflowResponse))]
// wake a card's agent (issue 6030)
[JsonSerializable(typeof(Features.WakeCardAgent.WakeCardAgentRequest))]
[JsonSerializable(typeof(Features.WakeCardAgent.WakeCardAgentResponse))]
[JsonSerializable(typeof(Features.WakeCardAgent.CancelCardWakeRequest))]
[JsonSerializable(typeof(Features.WakeCardAgent.CancelCardWakeResponse))]
[JsonSerializable(typeof(Core.CardContracts.CardAgentSeat))]
// give an agent a file (issue 6083)
[JsonSerializable(typeof(Features.KeepAttachment.KeepAttachmentRequest)), JsonSerializable(typeof(Features.KeepAttachment.KeepAttachmentResponse))]
[JsonSerializable(typeof(WaitForWorkflowRunRequest)), JsonSerializable(typeof(WaitForWorkflowRunResponse))]   // issue 6379: workflow_wait
[JsonSerializable(typeof(Mcp.WorkflowCallAnswer))]   // issue 6774: workflow_call
[JsonSerializable(typeof(BoardCardAgentStopped))]   // issue 6086: the card's agent stopped for a workflow step
// the chat with any other session (issue 7040)
[JsonSerializable(typeof(Features.SessionChat.GetSessionMessagesResponse))]
[JsonSerializable(typeof(Features.SessionChat.MessageSessionResponse))]
[JsonSerializable(typeof(SessionChatEndpoints.MessageSessionBody))]
// issue 5696: the agent and model of a step's next turn
[JsonSerializable(typeof(Core.ModelPicks.SessionModelPick))]
[JsonSerializable(typeof(ModelPickEndpoints.ModelPickBody))]
// issue 5696: the agents at the daily cap
[JsonSerializable(typeof(Features.ExtraUsage.ExtraUsageList)), JsonSerializable(typeof(Features.ExtraUsage.ExtraUsageRow))]
[JsonSerializable(typeof(Features.ExtraUsage.DecideExtraUsageRequest))]
[JsonSerializable(typeof(QuotaAlerted)), JsonSerializable(typeof(QuotaDecided))]
// issue 7039: the rows of the last-start answer
[JsonSerializable(typeof(Features.GetLastStart.LastStartRepo)), JsonSerializable(typeof(Features.GetLastStart.LastStartAgent))]
[JsonSerializable(typeof(Aw.Workshop.Core.Learn.LearnedRouteFact[]))]
// issue 6114: a drafted workshop file
[JsonSerializable(typeof(Features.DraftWorkshop.DraftWorkshopResponse))]
[JsonSerializable(typeof(Features.WriteWorkshopDraft.WriteWorkshopDraftRequest))]
[JsonSerializable(typeof(Features.WriteWorkshopDraft.WriteWorkshopDraftResponse))]
// issue 7047: how a repo's app starts
[JsonSerializable(typeof(Features.GetWorkshop.GetWorkshopResponse))]
[JsonSerializable(typeof(Features.ApproveWorkshop.ApproveWorkshopRequest))]
[JsonSerializable(typeof(Aw.Workshop.Core.WorkshopApproval))]
[JsonSerializable(typeof(Features.StartWorkshop.StartWorkshopRequest))]
[JsonSerializable(typeof(Features.ListWorkshopRuns.ListWorkshopRunsResponse))]
[JsonSerializable(typeof(Aw.Workshop.Core.WorkshopRun))]
[JsonSerializable(typeof(Aw.Workshop.Core.Proxy.WorkshopTrafficEntry))]
[JsonSerializable(typeof(Features.GetWorkshopXray.GetWorkshopXrayResponse))]
[JsonSerializable(typeof(Features.GetWorkshopBootstrap.GetWorkshopBootstrapResponse))]
// issue 6774: a column's skill and the agent's word on it
[JsonSerializable(typeof(BoardColumnStarted)), JsonSerializable(typeof(BoardColumnReported)), JsonSerializable(typeof(BoardColumnBriefSent))]
[JsonSerializable(typeof(Features.Mate.SwitchMateRequest))]   // issue 5696: another agent goes on as the Mate
internal sealed partial class SindriEngineJsonContext : JsonSerializerContext;
