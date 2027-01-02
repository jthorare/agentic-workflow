using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Evolve;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Features.GetProposal;
using Aw.Sindri.Features.ListProposals;
using Aw.Sindri.Features.RejectProposal;
using Aw.Sindri.Features.ReleaseProposal;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// The proposal routes (issue 3787, piece 3): GET /sindri/proposals[?state=] lists them, GET /sindri/proposals/{id} reads one, and POST /sindri/proposals/{id}/reject and /release take a person
/// or an agent session. A bad id or state is a 400 SND-CLI-003. A proposal's text is model output, so a session caller, and a caller that sends fence=1, gets it inside the untrusted fence (#4219).
/// </summary>
internal static class ProposalEndpoints
{
    internal static RouteGroupBuilder MapProposalReads(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/proposals", static async (string? state, string? fence, IService<ListProposalsRequest, ListProposalsResponse> service, ICallerContextAccessor callers, IProposalFencing fencing, CancellationToken ct) =>
        {
            var parsed = State(state);
            return parsed.IsError
                ? ((Result<ListProposalsResponse>)parsed.Error).ToHttpResult()
                : Answer(await service.Handle(new ListProposalsRequest(parsed.Value), ct).ConfigureAwait(false), fence, callers, fencing);
        })
            .WithContract<Contracts.Home.Http.ListProposalsResponse>();
        _ = group.MapGet("/proposals/{id}", static async (string id, string? fence, IService<GetProposalRequest, GetProposalResponse> service, ICallerContextAccessor callers, IProposalFencing fencing, CancellationToken ct) =>
        {
            var parsed = Id(id);
            return parsed.IsError
                ? ((Result<GetProposalResponse>)parsed.Error).ToHttpResult()
                : Answer(await service.Handle(new GetProposalRequest(parsed.Value), ct).ConfigureAwait(false), fence, callers, fencing);
        })
            .WithContract<Contracts.Home.Http.GetProposalResponse>();
        return group;
    }

    internal static RouteGroupBuilder MapProposalWrites(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/proposals/{id}/reject", static async (string id, string? fence, IService<RejectProposalRequest, RejectProposalResponse> service, ICallerContextAccessor callers, IProposalFencing fencing, CancellationToken ct) =>
        {
            var parsed = Id(id);
            return parsed.IsError
                ? ((Result<RejectProposalResponse>)parsed.Error).ToHttpResult()
                : Answer(await service.Handle(new RejectProposalRequest(parsed.Value), ct).ConfigureAwait(false), fence, callers, fencing);
        })
            .WithContract<Contracts.Home.Http.RejectProposalResponse>();
        _ = group.MapPost("/proposals/{id}/release", static async (string id, string? fence, IService<ReleaseProposalRequest, ReleaseProposalResponse> service, ICallerContextAccessor callers, IProposalFencing fencing, CancellationToken ct) =>
        {
            var parsed = Id(id);
            return parsed.IsError
                ? ((Result<ReleaseProposalResponse>)parsed.Error).ToHttpResult()
                : Answer(await service.Handle(new ReleaseProposalRequest(parsed.Value), ct).ConfigureAwait(false), fence, callers, fencing);
        })
            .WithContract<Contracts.Home.Http.ReleaseProposalResponse>();
        return group;
    }

    private static IResult Answer<T>(Result<T> answer, string? fence, ICallerContextAccessor callers, IProposalFencing fencing) =>
        answer.IsError || (callers.Current?.Class != CallerClass.Session && !string.Equals(fence, "1", StringComparison.Ordinal))
            ? answer.ToHttpResult()
            : fencing.Fenced(answer.Value);

    private static Result<ProposalId> Id(string id) =>
        ProposalId.TryFrom(id, out var parsed) ? parsed : SindriErrors.InvalidInput.With("'" + SafeText.Line(SafeText.Escape(id), 80) + "' isn't a proposal id (prp_…)");

    // why: 'state' is optional; when given it must name a state, so a typo never reads as "all" and a number never reads as a state
    private static Result<ProposalState?> State(string? state)
    {
        if (state is null)
        {
            return (ProposalState?)null;
        }

        foreach (var value in Enum.GetValues<ProposalState>())
        {
            if (string.Equals(value.ToString(), state, StringComparison.OrdinalIgnoreCase))
            {
                return (ProposalState?)value;
            }
        }

        return SindriErrors.InvalidInput.With("'" + SafeText.Line(SafeText.Escape(state), 40) + "' isn't a proposal state (proposed, staged, held, published, merged, rejected)");
    }
}
