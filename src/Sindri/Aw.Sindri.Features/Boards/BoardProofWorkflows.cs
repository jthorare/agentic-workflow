using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Templates;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>Makes a board's own copies of the proof workflows. One that exists keeps its steps, so a second run changes nothing the owner edited.</summary>
/// <param name="workflows">The workflows.</param>
/// <param name="maker">Makes one.</param>
/// <param name="switcher">Turns one on, as the owner who asked.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class BoardProofWorkflows(IWorkflowStore workflows, IWorkflowMaker maker, IWorkflowSwitch switcher)
{
    private const int IdLength = 8;

    internal static WorkflowSlug SlugOf(string stage, BoardId board)
    {
        var id = board.Value[(board.Value.LastIndexOf('_') + 1)..];
        return WorkflowSlug.From($"{stage}-{id[..Math.Min(IdLength, id.Length)]}");
    }

    internal async ValueTask<Result<IReadOnlyList<BoardProofWorkflow>>> Install(
        BoardId board, string repo, string checkout, string by, CancellationToken cancellationToken)
    {
        var listed = await workflows.List(includeArchived: false, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        List<BoardProofWorkflow> done = [];
        foreach (var template in BoardProofTemplates.For(repo, checkout))
        {
            var slug = SlugOf(template.Stage, board);
            var one = await Put(template, slug, listed.Value.FirstOrDefault(r => r.Slug == slug), by, cancellationToken).ConfigureAwait(false);
            if (one.IsError)
            {
                return one.Error;
            }

            done.Add(one.Value);
        }

        return done;
    }

    private async ValueTask<Result<BoardProofWorkflow>> Put(
        BoardProofTemplate template, WorkflowSlug slug, WorkflowRecord? found, string by, CancellationToken cancellationToken)
    {
        if (found is null)
        {
            var made = await maker.Make(slug, template.Spec, by, cancellationToken).ConfigureAwait(false);
            if (made.IsError)
            {
                // why not a refusal: the review skill may not be installed here, and the gate works without the workflow that starts it
                return !template.TurnsOn && string.Equals(made.Error.Code, SindriErrors.GraphFindings.Code, StringComparison.Ordinal)
                    ? new BoardProofWorkflow(slug.Value, Made: false, On: false, made.Error.Message)
                    : made.Error;
            }
        }

        var on = found?.ActiveRevision is not null;
        if (!on && template.TurnsOn)
        {
            var turned = await switcher.TurnOn(slug, by, cancellationToken).ConfigureAwait(false);
            if (turned.IsError)
            {
                return turned.Error;
            }

            on = true;
        }

        return new BoardProofWorkflow(slug.Value, found is null, on);
    }
}
