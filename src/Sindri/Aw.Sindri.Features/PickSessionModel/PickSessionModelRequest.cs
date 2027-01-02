using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.ModelPicks;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.PickSessionModel;

/// <summary>
/// Let a workflow step go on with another agent or model once its turn ends (POST /sindri/sessions/{provider}/{id}/model-pick; a person
/// only).
/// </summary>
/// <param name="Ref">The step's session.</param>
/// <param name="Agent">The agent that takes over.</param>
/// <param name="Model">Its model, or null for the agent's default.</param>
public sealed record PickSessionModelRequest(SessionRef Ref, AgentId Agent, string? Model) : ICommand<SessionModelPick>;
