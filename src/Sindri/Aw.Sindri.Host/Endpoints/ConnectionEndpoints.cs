using Aw.Kernel.Services;
using Aw.Sindri.Features.AddConnection;
using Aw.Sindri.Features.GetConnection;
using Aw.Sindri.Features.ListConnections;
using Aw.Sindri.Features.RemoveConnection;
using Aw.Sindri.Features.RenameConnection;
using Aw.Sindri.Features.TestConnection;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// The connection routes (connections PR 10a): GET /sindri/connections and /{name}, POST /sindri/connections (add), /{name}/test, /{name}/signin and /{name}/rename (the body is {"label"}), PUT /{name}/key (the body is {"key"} or {"keyEnv"}; #4358), DELETE /{name}.
/// Each binds, calls one service and maps the result. No route refuses an agent session (owner decision D2), and no answer holds a token.
/// </summary>
internal static class ConnectionEndpoints
{
    internal static RouteGroupBuilder MapConnectionReads(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/connections", static async (IService<ListConnectionsRequest, ListConnectionsResponse> service, CancellationToken ct)
            => (await service.Handle(new ListConnectionsRequest(), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Connections.ConnectionList>();
        _ = group.MapGet("/connections/{name}", static async (string name, IService<GetConnectionRequest, GetConnectionResponse> service, CancellationToken ct)
            => (await service.Handle(new GetConnectionRequest(name), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Connections.ConnectionOne>();
        return group;
    }

    internal static RouteGroupBuilder MapConnectionWrites(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/connections", static async (AddConnectionRequest request, IService<AddConnectionRequest, AddConnectionResponse> service, CancellationToken ct)
            => (await service.Handle(request, ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Connections.AddConnectionBody, Contracts.Connections.ConnectionAdded>();
        _ = group.MapPost("/connections/{name}/test", static async (string name, IService<TestConnectionRequest, TestConnectionResponse> service, CancellationToken ct)
            => (await service.Handle(new TestConnectionRequest(name), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Connections.ConnectionTested>();
        _ = group.MapPost("/connections/{name}/signin", static async (string name, IService<SignInConnectionRequest, AddConnectionResponse> service, CancellationToken ct)
            => (await service.Handle(new SignInConnectionRequest(name), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Connections.ConnectionAdded>();
        _ = group.MapPut("/connections/{name}/key", static async (string name, ReplaceConnectionKeyBody body, IService<ReplaceConnectionKeyRequest, ReplaceConnectionKeyResponse> service, CancellationToken ct)
            => (await service.Handle(body.ToRequest(name), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Connections.ReplaceConnectionKeyBody, Contracts.Connections.ConnectionKeyReplaced>();
        _ = group.MapPost("/connections/{name}/rename", static async (string name, RenameConnectionBody body, IService<RenameConnectionRequest, RenameConnectionResponse> service, CancellationToken ct)
            => (await service.Handle(body.ToRequest(name), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Connections.RenameConnectionBody, Contracts.Connections.ConnectionRenamed>();
        _ = group.MapDelete("/connections/{name}", static async (string name, IService<RemoveConnectionRequest, RemoveConnectionResponse> service, CancellationToken ct)
            => (await service.Handle(new RemoveConnectionRequest(name), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Connections.ConnectionRemoved>();
        return group;
    }
}
