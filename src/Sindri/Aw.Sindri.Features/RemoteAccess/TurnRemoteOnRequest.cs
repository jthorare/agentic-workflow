using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>The owner turns remote access on (POST /sindri/remote/on, 'sindri remote on'): the remote port opens now and again after every restart.</summary>
internal sealed record TurnRemoteOnRequest : ICommand<RemoteStatusResponse>;
