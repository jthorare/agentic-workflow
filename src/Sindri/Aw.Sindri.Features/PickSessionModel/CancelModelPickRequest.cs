using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.ModelPicks;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.PickSessionModel;

/// <summary>Take the waiting pick back (DELETE /sindri/sessions/{provider}/{id}/model-pick; a person only). With none waiting it changes nothing.</summary>
/// <param name="Ref">The step's session.</param>
public sealed record CancelModelPickRequest(SessionRef Ref) : ICommand<SessionModelPick>;
