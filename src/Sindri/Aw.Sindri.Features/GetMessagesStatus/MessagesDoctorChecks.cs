using System.Globalization;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Messages;
using Aw.Sindri.Core.Secrets;

namespace Aw.Sindri.Features.GetMessagesStatus;

/// <summary>
/// The four 'messages:*' doctor rows (messages spec §8.4, §14 M1f, T1): token (where it lives, a leftover token variable), sync (when the poll last read),
/// store (messages.db opens, how many conversations) and model (off: no message text goes to a model in Release 1). With no 'slack:messages' connection
/// every row is Ok and reads 'not configured', so an owner who never connects Slack keeps a clean doctor. No row holds a token, a name or message text.
/// </summary>
/// <param name="connections">Reads the 'slack:messages' connection.</param>
/// <param name="store">Reads messages.db.</param>
/// <param name="ledger">Reads the last poll.</param>
/// <param name="environment">Reads the process environment.</param>
internal sealed class MessagesDoctorChecks(IConnectionStore connections, IMessagesStore store, ILedgerReader ledger, IEnvironmentReader environment) : IDoctorChecks
{
    internal const string Token = "messages:token";
    internal const string Sync = "messages:sync";
    internal const string Store = "messages:store";
    internal const string Model = "messages:model";

    private const string ConnectFix = "sindri messages connect";
    private static readonly string[] _leftoverVariables = ["SLACK_TOKEN", "AW_MESSAGES_TOKEN"];

    public async ValueTask<IReadOnlyList<DoctorCheck>> Run(CancellationToken cancellationToken)
    {
        var name = ConnectionName.Parse(MessagesConnection.Name).Value;
        var found = await connections.Get(name, cancellationToken).ConfigureAwait(false);
        var connection = found.IsSuccess ? found.Value : null;
        return
        [
            TokenRow(connection),
            await SyncRow(connection, cancellationToken).ConfigureAwait(false),
            await StoreRow(connection, cancellationToken).ConfigureAwait(false),
            Row(Model, CheckState.Ok, connection is null ? NotConfigured("no model reads Messages in Release 1") : "off: no message text goes to a model", fix: null),
        ];
    }

    private static DoctorCheck Row(string name, CheckState state, string detail, string? fix) => new(name, state, detail, fix);

    private static string NotConfigured(string why) => $"not configured ({why})";

    private DoctorCheck TokenRow(Connection? connection)
    {
        // why: a leftover token variable is a Slack token in the environment even when Messages is not connected (spec §11); only its name is shown
        var leftover = _leftoverVariables.Where(v => environment.Get(v) is not null).ToArray();
        if (leftover.Length > 0)
        {
            return Row(Token, CheckState.Warn, $"{string.Join(' ', leftover)} is set in this process's environment: a Slack token the Messages page never reads", $"unset {string.Join(' ', leftover)}");
        }

        if (connection is null)
        {
            return Row(Token, CheckState.Ok, NotConfigured("run sindri messages connect"), fix: null);
        }

        if (connection.Status != ConnectionStatus.Connected)
        {
            return Row(Token, CheckState.Warn, $"token: {connection.StatusReason ?? "needs sign-in"}", ConnectFix);
        }

        return connection.SecretPointer?.Scheme switch
        {
            SecretScheme.Keychain => Row(Token, CheckState.Ok, $"token: stored in the keychain; workspace {Workspace(connection)}", fix: null),
            SecretScheme.File => Row(Token, CheckState.Ok, $"token: stored in an owner-only file (no keychain on this box); workspace {Workspace(connection)}", fix: null),
            null => Row(Token, CheckState.Warn, "token: the connection holds no secret", ConnectFix),
            SecretScheme.Env or SecretScheme.OnePassword => Row(Token, CheckState.Warn, "token: stored outside the keychain and the owner-only file", ConnectFix),
            _ => throw new ArgumentOutOfRangeException(nameof(connection), connection.SecretPointer?.Scheme, "not a secret scheme"),
        };
    }

    private static string Workspace(Connection connection) => connection.Config.GetValueOrDefault(MessagesConnection.WorkspaceKey, "unknown");

    private async ValueTask<DoctorCheck> SyncRow(Connection? connection, CancellationToken cancellationToken)
    {
        if (connection is null)
        {
            return Row(Sync, CheckState.Ok, NotConfigured("no Slack connection"), fix: null);
        }

        var latest = await ledger.LatestByKeyPrefix($"{EventTypes.ConnectionPolled}:{MessagesConnection.Name}:", cancellationToken).ConfigureAwait(false);
        if (latest.IsError)
        {
            return Row(Sync, CheckState.Warn, $"{latest.Error.Code}: {latest.Error.Message}", fix: null);
        }

        return latest.Value is { } polled
            ? Row(Sync, CheckState.Ok, $"poll path: last read {polled.Envelope.OccurredAt.UtcDateTime.ToString("yyyy-MM-dd HH:mm'Z'", CultureInfo.InvariantCulture)}", fix: null)
            : Row(Sync, CheckState.Ok, "poll path: no read yet", fix: null);
    }

    private async ValueTask<DoctorCheck> StoreRow(Connection? connection, CancellationToken cancellationToken)
    {
        if (connection is null)
        {
            return Row(Store, CheckState.Ok, NotConfigured("no messages.db yet"), fix: null);
        }

        var conversations = await store.Conversations(cancellationToken).ConfigureAwait(false);
        if (conversations.IsError)
        {
            return Row(Store, CheckState.Fail, $"{conversations.Error.Code}: {conversations.Error.Message}", "sindri messages doctor; sindri messages purge rebuilds the cache");
        }

        var count = conversations.Value.Count;
        return Row(Store, CheckState.Ok, string.Create(CultureInfo.InvariantCulture, $"messages.db opens: {count} conversation{(count == 1 ? string.Empty : "s")}"), fix: null);
    }
}
