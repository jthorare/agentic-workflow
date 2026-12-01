using System.Globalization;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Messages;
using Aw.Sindri.Core.Secrets;

namespace Aw.Sindri.Features.MessagesDoctor;

/// <summary>
/// Doctor's Messages rows (messages spec §5.1, §8.1, §9.1, §14 T1): 'messages:token' (where the slack:messages token lives, never its value),
/// 'messages:sync' (the last read, in the status route's words), 'messages:store' (messages.db opens, with its counts) and 'messages:model' (the model gist is
/// off in Release 1). With no slack:messages connection every row is 'ok ... not configured'. No call reaches Slack.
/// </summary>
/// <param name="connections">The connection store.</param>
/// <param name="ledger">The ledger, for the last 'messages.synced'.</param>
/// <param name="store">messages.db.</param>
/// <param name="clock">Now and the owner's time zone.</param>
/// <param name="environment">The process environment, read for a leftover Slack token variable (its name only, never its value).</param>
internal sealed class MessagesDoctorChecks(IConnectionStore connections, ILedgerReader ledger, IMessagesStore store, TimeProvider clock, IEnvironmentReader environment) : IDoctorChecks
{
    internal const string TokenName = "messages:token";
    internal const string SyncName = "messages:sync";
    internal const string StoreName = "messages:store";
    internal const string ModelName = "messages:model";

    internal const string NotConnected = "not configured (no slack:messages connection; sindri messages connect)";

    private const string Connect = "sindri messages connect";
    private static readonly string[] _leftoverVariables = ["SLACK_TOKEN", "AW_MESSAGES_TOKEN"];

    public async ValueTask<IReadOnlyList<DoctorCheck>> Run(CancellationToken cancellationToken)
    {
        var found = await MessagesConnectionLookup.Find(connections, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return [.. Every(CheckState.Warn, $"not checked: the connection store answered {found.Error.Code}")];
        }

        if (found.Value is not { } connection)
        {
            return [.. WithLeftover(Every(CheckState.Ok, NotConnected))];
        }

        return [.. WithLeftover([Token(connection), await Sync(cancellationToken).ConfigureAwait(false), await Store(cancellationToken).ConfigureAwait(false), Model()])];
    }

    // why: a leftover token variable is a Slack token in the environment, connected or not (messages spec §11); the row names the variable, never its value
    private DoctorCheck[] WithLeftover(DoctorCheck[] rows)
    {
        var leftover = _leftoverVariables.Where(v => environment.Get(v) is not null).ToArray();
        if (leftover.Length == 0)
        {
            return rows;
        }

        var names = string.Join(' ', leftover);
        rows[0] = new(TokenName, CheckState.Warn, $"{names} is set in this process's environment: a Slack token the Messages page never reads", $"unset {names}");
        return rows;
    }

    private static DoctorCheck[] Every(CheckState state, string detail) =>
    [
        new(TokenName, state, detail, Fix: null),
        new(SyncName, state, detail, Fix: null),
        new(StoreName, state, detail, Fix: null),
        new(ModelName, state, detail, Fix: null),
    ];

    private static DoctorCheck Token(Connection connection) => (connection.SecretPointer, connection.Status) switch
    {
        (null, _) => new(TokenName, CheckState.Fail, "slack:messages holds no token", Connect),
        (_, ConnectionStatus.NeedsSignIn or ConnectionStatus.Error) => new(TokenName, CheckState.Warn, $"slack:messages is {Words(connection.Status)}", Connect),
        ({ Scheme: SecretScheme.Keychain }, _) => new(TokenName, CheckState.Ok, "stored in the keychain", Fix: null),
        ({ Scheme: SecretScheme.File }, _) => new(TokenName, CheckState.Ok, "stored in an owner-only file (this box has no keychain)", Fix: null),
        _ => new(TokenName, CheckState.Ok, "stored outside the keychain", Fix: null),
    };

    private static string Words(ConnectionStatus status) => status == ConnectionStatus.NeedsSignIn ? "waiting for a new token" : "failing its connection test";

    private async ValueTask<DoctorCheck> Sync(CancellationToken cancellationToken)
    {
        var synced = await ledger.Latest(EventTypes.MessagesSynced, cancellationToken).ConfigureAwait(false);
        if (synced.IsError)
        {
            return new(SyncName, CheckState.Warn, $"not checked: the ledger answered {synced.Error.Code}", Fix: null);
        }

        var now = clock.GetUtcNow();
        var lastRead = synced.Value?.Envelope.OccurredAt;
        var words = MessagesSyncWords.Of(connected: true, lastRead, now, clock.LocalTimeZone);
        return lastRead is not { } read || MessagesSyncWords.IsLive(read, now)
            ? new(SyncName, CheckState.Ok, words, Fix: null)
            : new(SyncName, CheckState.Warn, words, "sindri services run messages-sync");
    }

    private async ValueTask<DoctorCheck> Store(CancellationToken cancellationToken)
    {
        var summary = await store.Summary(cancellationToken).ConfigureAwait(false);
        if (summary.IsError)
        {
            return new(StoreName, CheckState.Fail, $"{summary.Error.Code}: messages.db can't be read", "sindri messages purge rebuilds the cache");
        }

        return summary.Value is not { } counts
            ? new(StoreName, CheckState.Ok, "no messages.db yet (the first sync writes it)", Fix: null)
            : new(StoreName, CheckState.Ok, string.Create(CultureInfo.InvariantCulture, $"{counts.Conversations} conversations, {counts.Messages} messages, {counts.Gaps} gaps"), Fix: null);
    }

    private static DoctorCheck Model() => new(ModelName, CheckState.Ok, "model gist is off (Release 1 titles are plain text)", Fix: null);
}
