using Aw.CodeIndex.Core;
using Aw.CodeIndex.Core.Planning;
using Aw.Kernel;
using Aw.Kernel.Data;
using Microsoft.Data.Sqlite;

namespace Aw.CodeIndex.Infrastructure.Store;

// why: a first build of a large repo takes hours, and each restart of the control plane used to throw its files away (issue 5680). The marks are meta rows of the build file;
// a publish deletes them, so a published index holds none.
internal sealed partial class SqliteIndexBuild
{
    private const string ForgetBlobs = "UPDATE files SET blob = ''";

    private const string WriteMarks = "INSERT OR REPLACE INTO meta(key, value) VALUES ('resume_stamp', $stamp), ('resume_base', $base)";

    private const string StampMark = "SELECT value FROM meta WHERE key = 'resume_stamp'";

    private const string BaseMark = "SELECT value FROM meta WHERE key = 'resume_base'";

    private const string DeleteMarks = "DELETE FROM meta WHERE key IN ('resume_stamp', 'resume_base')";

    private const string DeleteMeta = "DELETE FROM meta WHERE key NOT IN ('resume_stamp', 'resume_base')";

    private bool _resumable = resumed;
    private bool _kept;

    public bool Resumed { get; } = resumed;

    public void Keep() => _kept = _resumable;

    /// <summary>
    /// Records the stamp this build reads files under, so a later build can go on from it. When every file is read again, the copied files lose their blob until they are,
    /// which is how that build tells them apart, and the index they were copied from does not matter; otherwise the build may go on only while that index is live.
    /// </summary>
    internal ValueTask<Result<Unit>> MarkInterruptible(string stamp, CancellationToken cancellationToken)
        => SqliteFailure.Guard("Marking the build", async () => await WriteMark(stamp, cancellationToken).ConfigureAwait(false));

    /// <summary>Whether the build file at the other end of the connection can be gone on with.</summary>
    internal static async Task<bool> CanResume(SqliteConnection connection, string stamp, string? live, CancellationToken cancellationToken)
        => await Sql.Count(connection, "PRAGMA user_version", cancellationToken).ConfigureAwait(false) == CodeIndexRules.SchemaVersion
            && string.Equals(await Sql.Scalar(connection, StampMark, cancellationToken).ConfigureAwait(false) as string, stamp, StringComparison.Ordinal)
            && await Sql.Scalar(connection, BaseMark, cancellationToken).ConfigureAwait(false) is string copied
            && (copied.Length == 0 || string.Equals(copied, live, StringComparison.Ordinal))
            && string.Equals(await Sql.Scalar(connection, "PRAGMA quick_check(1)", cancellationToken).ConfigureAwait(false) as string, "ok", StringComparison.Ordinal);

    private async Task<Result<Unit>> WriteMark(string stamp, CancellationToken cancellationToken)
    {
        if (!string.Equals(await Sql.Scalar(connection, "PRAGMA journal_mode = WAL", cancellationToken).ConfigureAwait(false) as string, "wal", StringComparison.OrdinalIgnoreCase))
        {
            return DataErrors.Unavailable.With("The build file could not go back to WAL mode, so a stopped build could not go on with it.");
        }

        var carries = BuildPlanner.StructureHolds(Previous?.Layers ?? [], stamp);
        var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            if (!carries)
            {
                _ = await Sql.Run(connection, ForgetBlobs, cancellationToken, transaction).ConfigureAwait(false);
            }

            var command = Sql.Command(connection, WriteMarks, transaction)
                .With("$stamp", stamp)
                .With("$base", carries ? target.Files.LiveUlid(target.Repo) : string.Empty);
            await using (command.ConfigureAwait(false))
            {
                _ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        target.Files.RecordInterruptible(target.Repo, target.Ulid);
        _resumable = true;
        return Unit.Value;
    }
}
