using Aw.Kernel.Services;
using Aw.Sindri.Features.LibraryRoots;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>Settings -> Library's writes (PR review page spec §6.3): add a folder, remove one, turn the aw folder on or off.</summary>
internal static class LibraryRootEndpoints
{
    internal static RouteGroupBuilder MapLibraryRootWrites(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/library/roots", static async (AddLibraryRootRequest request, IService<AddLibraryRootRequest, LibraryRootResponse> service, CancellationToken ct) =>
            (await service.Handle(request, ct).ConfigureAwait(false)).ToHttpResult());
        _ = group.MapDelete("/library/roots/{name}", static async (string name, IService<RemoveLibraryRootRequest, LibraryRootResponse> service, CancellationToken ct) =>
            (await service.Handle(new RemoveLibraryRootRequest(Uri.UnescapeDataString(name)), ct).ConfigureAwait(false)).ToHttpResult());
        _ = group.MapPost("/library/aw", static async (SetLibraryAwRequest request, IService<SetLibraryAwRequest, LibraryRootResponse> service, CancellationToken ct) =>
            (await service.Handle(request, ct).ConfigureAwait(false)).ToHttpResult());
        return group;
    }
}
