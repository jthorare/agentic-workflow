using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.RemoteAccess;

/// <summary>The owner turns remote access off (POST /sindri/remote/off, 'sindri remote off'): the port closes and every open remote connection ends. Paired devices stay paired.</summary>
internal sealed record TurnRemoteOffRequest : ICommand<RemoteStatusResponse>;
