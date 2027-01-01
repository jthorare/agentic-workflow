using System.Globalization;
using Aw.Kernel.Data;
using Aw.Sindri.Core.PhonePush;
using Aw.Sindri.Core.Remote;
using Microsoft.Data.Sqlite;

namespace Aw.Sindri.Infrastructure.Remote;

/// <summary>The statements and row mapping of the paired-device store.</summary>
internal static class PairedDeviceSql
{
    private const string Columns = "SELECT id, name, paired_at, last_seen_at, revoked_at, revoked_by, paired_by";

    internal const string SelectDevice = Columns + ", push_token IS NOT NULL, push_expired FROM paired_devices";

    internal const string SelectPushTargets =
        Columns + ", push_token IS NOT NULL, push_expired, push_token, push_environment, push_needs_you, push_pr_ready, push_mate_update " +
            "FROM paired_devices WHERE push_token IS NOT NULL AND revoked_at IS NULL ORDER BY push_given_at DESC, id DESC";

    // why: a read doesn't migrate, so a ledger older than the address columns is read without them
    internal const string SelectDeviceWithoutPush = Columns + ", 0, 0 FROM paired_devices";

    // why: the revoke test sits in the UPDATE, so an address that lost a race with a revoke is not stored
    internal const string SetPush = "UPDATE paired_devices SET push_token = $token, push_environment = $environment, push_given_at = $at, " +
        "push_expired = 0, push_needs_you = COALESCE($needs, push_needs_you), push_pr_ready = COALESCE($pr, push_pr_ready), " +
            "push_mate_update = COALESCE($mate, push_mate_update) " +
        "WHERE id = $id AND revoked_at IS NULL AND ($token IS NULL OR NOT EXISTS (SELECT 1 FROM remote_state WHERE id = 1 AND enabled = 0))";

    internal const string ForgetGonePush =
        "UPDATE paired_devices SET push_token = NULL, push_environment = NULL, push_given_at = NULL, push_expired = 1 " +
            "WHERE push_token = $token AND ($since IS NULL OR push_given_at <= $since)";

    private const string ResetPush = "push_token = NULL, push_environment = NULL, push_given_at = NULL, " +
        "push_expired = 0, push_needs_you = 1, push_pr_ready = 1, push_mate_update = 1";

    internal const string ClearAllPush = "UPDATE paired_devices SET " + ResetPush;

    internal const string Revoke =
        "UPDATE paired_devices SET revoked_at = $now, revoked_by = $by, " + ResetPush + " WHERE id = $id AND revoked_at IS NULL";

    // why: the test "still unused, not replaced and unexpired" sits in the UPDATE itself, so two attempts with the same code can't both change the row (specs/tla/RemotePairing, gaps/ReadThenConsume)
    internal const string Consume =
        "UPDATE pair_codes SET consumed_at = $now, device_id = $device WHERE code_hash = $hash AND consumed_at IS NULL AND burned_at IS NULL AND expires_at > $now";

    internal const string SelectLiveCode = "SELECT id FROM pair_codes WHERE code_hash = $hash AND consumed_at IS NULL AND burned_at IS NULL AND expires_at > $now";

    internal const string RetireOlder = "UPDATE pair_codes SET burned_at = $now WHERE consumed_at IS NULL AND burned_at IS NULL";

    internal const string DropOld = "DELETE FROM pair_codes WHERE created_at < $before";

    internal const string InsertCode = "INSERT INTO pair_codes (id, code_hash, created_at, expires_at, minted_by) VALUES ($id, $hash, $now, $expires, $by)";

    internal const string SelectMinter = "SELECT minted_by FROM pair_codes WHERE code_hash = $hash";

    internal const string InsertDevice = "INSERT INTO paired_devices (id, name, token_hash, paired_at, paired_by) VALUES ($id, $name, $hash, $now, $by)";

    internal const string SetState =
        "INSERT INTO remote_state (id, enabled, changed_at, changed_by) VALUES (1, $enabled, $now, $by) " +
        "ON CONFLICT (id) DO UPDATE SET enabled = excluded.enabled, changed_at = excluded.changed_at, changed_by = excluded.changed_by";

    internal static string Stamp(DateTimeOffset at) => at.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    internal static DateTimeOffset Time(string text) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    internal sealed class DeviceMapper : IRowMapper<PairedDevice>
    {
        internal static readonly DeviceMapper Instance = new();

        public PairedDevice Map(SqliteDataReader reader) => new(
            DeviceId.From(reader.GetString(0)),
            reader.GetString(1),
            Time(reader.GetString(2)),
            reader.IsDBNull(3) ? null : Time(reader.GetString(3)),
            reader.IsDBNull(4) ? null : Time(reader.GetString(4)),
            reader.IsDBNull(5) ? null : reader.GetString(5))
        {
            PairedBy = reader.IsDBNull(6) ? null : reader.GetString(6),
            Notifications = reader.GetInt64(7) != 0,
            PushExpired = reader.GetBoolean(8),
        };
    }

    internal sealed class TargetMapper : IRowMapper<(PairedDevice Device, PushAddress Address)>
    {
        internal static readonly TargetMapper Instance = new();

        public (PairedDevice Device, PushAddress Address) Map(SqliteDataReader reader) => (
            DeviceMapper.Instance.Map(reader),
            new PushAddress(reader.GetString(9), string.Equals(reader.GetString(10), "sandbox", StringComparison.Ordinal) ? PushEnvironment.Sandbox
                : PushEnvironment.Production)
            {
                Categories = new PushCategories(reader.GetBoolean(11), reader.GetBoolean(12), reader.GetBoolean(13)),
            });
    }

    internal sealed class TextMapper : IRowMapper<string>
    {
        internal static readonly TextMapper Instance = new();

        public string Map(SqliteDataReader reader) => reader.GetString(0);
    }

    internal sealed class StateMapper : IRowMapper<RemoteState>
    {
        internal static readonly StateMapper Instance = new();

        public RemoteState Map(SqliteDataReader reader) => new(reader.GetInt32(0) != 0, Time(reader.GetString(1)), reader.GetString(2));
    }
}
