using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Messages;
using Aw.Sindri.Core.Secrets;

namespace Aw.Sindri.Features.ConnectMessages;

/// <summary>
/// Connect Slack for Messages (messages spec §5.1). With --manifest it answers the Release 1 app manifest and stores nothing. Otherwise, in order: the prefix
/// check (SND-MSG-030) before any call; auth.test through <see cref="ISlackClient"/> (SND-MSG-002, 003, 005, 019, 033 come through); the workspace check
/// against a stored connection (SND-MSG-024: the first connect fixes the workspace); then the token goes to one <see cref="IConnectionSecrets"/> entry and
/// the 'slack:messages' row is written with Preset null and the workspace, user and probeUrl in its Config. A reconnect keeps the row's CreatedAt and CreatedBy.
/// </summary>
/// <param name="slack">The Slack Web API.</param>
/// <param name="store">The connections.</param>
/// <param name="secrets">Stores the token.</param>
/// <param name="time">The clock.</param>
/// <param name="callers">Who is connecting.</param>
internal sealed class ConnectMessagesService(ISlackClient slack, IConnectionStore store, IConnectionSecrets secrets, TimeProvider time, ICallerContextAccessor callers)
    : IService<ConnectMessagesRequest, ConnectMessagesResponse>
{
    private readonly ISlackClient _slack = slack;
    private readonly IConnectionStore _store = store;
    private readonly IConnectionSecrets _secrets = secrets;
    private readonly TimeProvider _time = time;
    private readonly ICallerContextAccessor _callers = callers;

    public async ValueTask<Result<ConnectMessagesResponse>> Handle(ConnectMessagesRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Manifest)
        {
            return new ConnectMessagesResponse(Connection: null, Workspace: null, User: null, MessagesManifest.Yaml);
        }

        var token = SlackUserToken.Check(request.Token);
        if (token.IsError)
        {
            return token.Error;
        }

        var auth = await _slack.AuthTest(token.Value, cancellationToken).ConfigureAwait(false);
        if (auth.IsError)
        {
            return auth.Error;
        }

        var stored = await Stored(cancellationToken).ConfigureAwait(false);
        if (stored.IsError)
        {
            return stored.Error;
        }

        if (SlackMessagesConnection.SameWorkspace(stored.Value, auth.Value) is { } other)
        {
            return other;
        }

        var written = await Write(token.Value, auth.Value, stored.Value, cancellationToken).ConfigureAwait(false);
        return written.IsError
            ? written.Error
            : new ConnectMessagesResponse(MessagesConnection.Name, auth.Value.Workspace, auth.Value.User, Manifest: null);
    }

    // The stored connection, or null when there is none yet; any other store failure shows only its fixed title.
    private async ValueTask<Result<Connection?>> Stored(CancellationToken cancellationToken)
    {
        var found = await _store.Get(SlackMessagesConnection.Key, cancellationToken).ConfigureAwait(false);
        if (found.IsSuccess)
        {
            return found.Value;
        }

        return found.Error.Code == SindriErrors.ConnectionNotFound.Code
            ? Results.Success<Connection?>(value: null)
            : ConnectionFailures.Safe(found.Error);
    }

    // The secret first, then the row; a new row whose insert fails takes its secret back out, so no orphan entry stays.
    private async ValueTask<Result<Unit>> Write(string token, SlackAuth auth, Connection? stored, CancellationToken cancellationToken)
    {
        var pointer = _secrets.Store(SlackMessagesConnection.Key, new TokenSet(token, RefreshToken: null, ExpiresAt: null));
        if (pointer.IsError)
        {
            return ConnectionFailures.Safe(pointer.Error);
        }

        var row = Row(auth, pointer.Value, stored);
        var written = stored is null
            ? await _store.Insert(row, cancellationToken).ConfigureAwait(false)
            : await _store.Update(row, cancellationToken).ConfigureAwait(false);
        if (written.IsError && stored is null)
        {
            _ = _secrets.Delete(pointer.Value);
        }

        return written.IsError ? ConnectionFailures.Safe(written.Error) : Unit.Value;
    }

    // The 'slack:messages' row: Preset null, the auth.test ids and the probeUrl; a reconnect keeps who made it and when.
    private Connection Row(SlackAuth auth, SecretPointer pointer, Connection? stored)
    {
        var now = _time.GetUtcNow();
        var createdBy = stored?.CreatedBy ?? _callers.Current?.Actor ?? "unknown";
        return new Connection(SlackMessagesConnection.Key, ConnectionKind.Rest, Preset: null, MessagesConnection.Config(auth.Workspace, auth.User), pointer,
            ConnectionStatus.Connected, StatusReason: null, createdBy, stored?.CreatedAt ?? now, now, LastRefreshedAt: null);
    }
}
