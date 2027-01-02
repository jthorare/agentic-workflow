using Aw.Sindri.Core.Attachments;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Infrastructure.Attachments;

/// <summary>What <see cref="LaunchAttachments"/> reads; one that is not registered is null.</summary>
internal sealed record LaunchAttachmentSources(IAttachmentStore? Store, IWorkflowRunStore? Runs, IViewReader? Views, IBoardCards? Cards);
