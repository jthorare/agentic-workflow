using Aw.Kernel.Services;
using Aw.Sindri.Features.CodeIndexReads;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>GET /sindri/code-index/file-callers?repo=&amp;path=&amp;path=&amp;perFile=: the calls into the given files from files outside them, the callee symbol on each row.</summary>
internal static class GetCodeFileCallersEndpoint
{
    internal static RouteGroupBuilder MapGetCodeFileCallers(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/code-index/file-callers", static async (string? repo, string[]? path, int? perFile, IService<GetCodeFileCallersRequest, CodeFileCallersView> callers, CancellationToken ct) =>
        {
            var answer = await callers.Handle(new GetCodeFileCallersRequest(repo ?? string.Empty, path ?? [], perFile ?? 20), ct).ConfigureAwait(false);
            return answer.IsError ? HttpResults.Problem(answer.Error) : TypedResults.Ok(answer.Value);
        });
        return group;
    }
}
