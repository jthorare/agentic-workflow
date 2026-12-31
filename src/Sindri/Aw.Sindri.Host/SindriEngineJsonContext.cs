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

namespace Aw.Sindri.Host;

/// <summary>The JSON types of the workflow engine and everything else linux owns. A new one of this area goes here (issue 5664); SindriJson lists the context.</summary>
[JsonSerializable(typeof(CompleteStepRequest))]
[JsonSerializable(typeof(ListWorkflowBlocksResponse)), JsonSerializable(typeof(SearchWorkflowDocsResponse))]   // #2258 PR 8b: workflow_blocks and workflow_docs
[JsonSerializable(typeof(CreateWorkflowBody)), JsonSerializable(typeof(ApplyWorkflowOpsBody)), JsonSerializable(typeof(ReplaceWorkflowBody)), JsonSerializable(typeof(ValidateWorkflowBody)), JsonSerializable(typeof(ActivateWorkflowBody))]   // #2258 PR 8b: the workflow write bodies
[JsonSerializable(typeof(CreateWorkflowResponse)), JsonSerializable(typeof(ApplyWorkflowOpsResponse)), JsonSerializable(typeof(ReplaceWorkflowResponse)), JsonSerializable(typeof(ValidateWorkflowResponse)), JsonSerializable(typeof(ActivateWorkflowResponse)), JsonSerializable(typeof(PauseWorkflowResponse)), JsonSerializable(typeof(DeleteWorkflowResponse))]
[JsonSerializable(typeof(ListWorkflowsResponse)), JsonSerializable(typeof(GetWorkflowResponse)), JsonSerializable(typeof(ListWorkflowRunsResponse)), JsonSerializable(typeof(GetWorkflowRunResponse)), JsonSerializable(typeof(GetStepMessageResponse))]   // #2258 PR 8a: the workflow reads; GraphSpec and the node positions come with GetWorkflowResponse
[JsonSerializable(typeof(GetEndedSessionMessageResponse))]   // issue 7009: GET /sindri/sessions/{provider}/{id}/last-message
[JsonSerializable(typeof(ArmWorkflowTimerBody)), JsonSerializable(typeof(ArmWorkflowTimerRequest)), JsonSerializable(typeof(ArmWorkflowTimerResponse))]
[JsonSerializable(typeof(WorkflowNotifyPayload)), JsonSerializable(typeof(WorkflowNotesClearedPayload)), JsonSerializable(typeof(WorkflowNotesClearedPublic)), JsonSerializable(typeof(RunWorkflowBody)), JsonSerializable(typeof(RerunWorkflowRunBody)), JsonSerializable(typeof(Features.RerunWorkflowRun.RerunWorkflowRunResponse)), JsonSerializable(typeof(RunWorkflowResponse)), JsonSerializable(typeof(CancelWorkflowRunResponse)), JsonSerializable(typeof(Features.MarkWorkflowRunSeen.ClearNoticesRequest)), JsonSerializable(typeof(Features.MarkWorkflowRunSeen.ClearNoticesResponse)), JsonSerializable(typeof(Features.MarkWorkflowRunSeen.MarkWorkflowRunSeenResponse)), JsonSerializable(typeof(AgentNodeBody)), JsonSerializable(typeof(AgentNodeControlled))]
[JsonSerializable(typeof(TestWorkflowBody)), JsonSerializable(typeof(PinWorkflowOutputBody)), JsonSerializable(typeof(Features.TestWorkflow.TestWorkflowResponse)), JsonSerializable(typeof(Features.PinWorkflowOutput.PinWorkflowOutputResponse)), JsonSerializable(typeof(Features.PollConnections.ListTriggerEventsResponse)), JsonSerializable(typeof(Features.ListWorkflowTemplates.ListWorkflowTemplatesResponse))]   // Workflows page P0 (#3191): the test, pin, trigger-events and templates contracts
[JsonSerializable(typeof(WorkflowChangedPublic)), JsonSerializable(typeof(WorkflowRunPublic)), JsonSerializable(typeof(WorkflowNodePublic))]   // issue 2823: the public forms of the workflow lifecycle, run and node events
[JsonSerializable(typeof(WorkflowQuestionPayload)), JsonSerializable(typeof(WorkflowAnsweredPayload)), JsonSerializable(typeof(WorkflowQuestionPublic)), JsonSerializable(typeof(WorkflowAnsweredPublic)), JsonSerializable(typeof(AnswerQuestionBody)), JsonSerializable(typeof(AnswerQuestionResponse)), JsonSerializable(typeof(ActOnDecisionBody)), JsonSerializable(typeof(Features.HomeDecisions.ActOnDecisionResponse)), JsonSerializable(typeof(WorkflowResumeIntentPayload)), JsonSerializable(typeof(WorkflowResumeStoppedPayload)), JsonSerializable(typeof(ResumeWorkflowBody)), JsonSerializable(typeof(Features.WorkflowResume.ResumeWorkflowResponse))]   // agent-first PR 9: ask_owner and 'sindri answer'; issue 5251: Home decisions; issue 5252: exact-once workflow resume
[JsonSerializable(typeof(Features.WakeCardAgent.WakeCardAgentRequest)), JsonSerializable(typeof(Features.WakeCardAgent.WakeCardAgentResponse)), JsonSerializable(typeof(Features.WakeCardAgent.CancelCardWakeRequest)), JsonSerializable(typeof(Features.WakeCardAgent.CancelCardWakeResponse)), JsonSerializable(typeof(Core.Boards.CardAgentSeat))]   // wake a card's agent (issue 6030)
[JsonSerializable(typeof(Features.KeepAttachment.KeepAttachmentRequest)), JsonSerializable(typeof(Features.KeepAttachment.KeepAttachmentResponse))]   // give an agent a file (issue 6083)
[JsonSerializable(typeof(WaitForWorkflowRunRequest)), JsonSerializable(typeof(WaitForWorkflowRunResponse))]   // issue 6379: workflow_wait
[JsonSerializable(typeof(Mcp.WorkflowCallAnswer))]   // issue 6774: workflow_call
[JsonSerializable(typeof(BoardCardAgentStopped))]   // issue 6086: the card's agent stopped for a workflow step
[JsonSerializable(typeof(Features.SessionChat.GetSessionMessagesResponse)), JsonSerializable(typeof(Features.SessionChat.MessageSessionResponse)), JsonSerializable(typeof(SessionChatEndpoints.MessageSessionBody))]   // the chat with any other session (issue 7040)
[JsonSerializable(typeof(Features.GetLastStart.LastStartRepo)), JsonSerializable(typeof(Features.GetLastStart.LastStartAgent))]   // issue 7039: the rows of the last-start answer
[JsonSerializable(typeof(Core.Workshop.Learn.LearnedRouteFact[]))]
[JsonSerializable(typeof(Features.DraftWorkshop.DraftWorkshopResponse)), JsonSerializable(typeof(Features.WriteWorkshopDraft.WriteWorkshopDraftRequest)), JsonSerializable(typeof(Features.WriteWorkshopDraft.WriteWorkshopDraftResponse))]   // issue 6114: a drafted workshop file
[JsonSerializable(typeof(Features.GetWorkshop.GetWorkshopResponse)), JsonSerializable(typeof(Features.ApproveWorkshop.ApproveWorkshopRequest)), JsonSerializable(typeof(Core.Workshop.WorkshopApproval)), JsonSerializable(typeof(Features.StartWorkshop.StartWorkshopRequest)), JsonSerializable(typeof(Features.ListWorkshopRuns.ListWorkshopRunsResponse)), JsonSerializable(typeof(Core.Workshop.WorkshopRun)), JsonSerializable(typeof(Core.Workshop.Proxy.WorkshopTrafficEntry)), JsonSerializable(typeof(Features.GetWorkshopXray.GetWorkshopXrayResponse)), JsonSerializable(typeof(Features.GetWorkshopBootstrap.GetWorkshopBootstrapResponse))]   // issue 7047: how a repo's app starts
[JsonSerializable(typeof(BoardColumnStarted)), JsonSerializable(typeof(BoardColumnReported)), JsonSerializable(typeof(BoardColumnBriefSent))]   // issue 6774: a column's skill and the agent's word on it
[JsonSerializable(typeof(Features.Mate.SwitchMateRequest))]   // issue 5696: another agent goes on as the Mate
internal sealed partial class SindriEngineJsonContext : JsonSerializerContext;
