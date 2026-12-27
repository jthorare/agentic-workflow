using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Sessions;

namespace Aw.Sindri.Infrastructure.Boards;

/// <summary>
/// Direct horizontal Rex Wall sync over the `rex` CLI (boards spec PR 12, R5-06, DevEx-M2):
/// calls `rex` directly on a safe PATH (never `aw-meta-launch --viewer rex`), validates every session/socket/block id
/// against <see cref="RexBlockId"/> (rejecting `-S`, `-C`, `..`), probes `rex version`, creates `&lt;board&gt;-wall` via `rex new`
/// and tiles the tmux panes as columns (<see cref="RexWallColumns"/>); a Wall that exists gets only the agents it does not show yet.
/// External non-tmux Rex blocks (`rexBlock != null, tmux == null`) are listed/focused separately and surface partial-sync `SND-BOARD-006`.
/// </summary>
internal sealed class RexCliWallSync(IToolRunner runner, Func<string, string?> environment, IReadOnlyList<string>? systemFolders = null) : IRexWallSync
{
    private readonly RexCli _cli = new(runner, environment, systemFolders);
    private readonly RexWallColumns _columns = new(new RexCli(runner, environment, systemFolders));
    private readonly RexNativeWallTiler _nativeTiler = new(new RexCli(runner, environment, systemFolders));

    /// <inheritdoc/>
    public async ValueTask<Result<RexWallSyncOutcome>> Sync(RexWallSyncPlan plan, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (ValidatePlan(plan) is { } invalid)
        {
            return invalid;
        }

        var rex = _cli.Locate();
        if (rex is null)
        {
            return Unavailable("rex is not installed (fix: install the Rex app and its CLI)");
        }

        if (!_cli.Answers(rex, cancellationToken))
        {
            return Unavailable("the Rex server did not answer `rex version`");
        }

        return await Execute(rex, plan, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<RexWallSyncOutcome>> Execute(RexBinary rex, RexWallSyncPlan plan, CancellationToken cancellationToken)
    {
        var built = BuildColumns(rex, plan, cancellationToken);
        if (built.IsError)
        {
            return built.Error;
        }

        var (wall, existingId) = (built.Value, built.Value.SessionId);
        var tiled = new List<string>(wall.Tiled);
        var prepared = _nativeTiler.Prepare(rex, plan, existingId, cancellationToken);
        if (plan.BeforeMoves is { } record && prepared.Planned.Count > 0)
        {
            // why: the origin of every window is on the ledger before the first one leaves its session; a failed write stops the sync with nothing moved.
            var written = await record(prepared.Planned, cancellationToken).ConfigureAwait(false);
            if (written.IsError)
            {
                return written.Error;
            }
        }

        var native = _nativeTiler.Finish(rex, prepared, cancellationToken);
        tiled.AddRange(native.Tiled);
        var finalRatios = wall.Ratios.Count > 0 ? wall.Ratios : native.Ratios;
        string? warnCode = null;
        string? warnDetail = null;
        if (native.External.Count > 0)
        {
            warnCode = SindriErrors.RexWallPartialSync.Code;
            warnDetail = $"External non-tmux Rex block(s) left where they are (no window of their own, or a window shared with other blocks) and not tiled into {plan.SessionName}: {string.Join(", ", native.External)}";
        }

        return new RexWallSyncOutcome(plan.SessionName, tiled, native.External, finalRatios, warnCode, warnDetail) { Moved = native.Moved };
    }

    // The tmux side of the sync. With no tmux pane it only says which Wall session exists, for the native blocks.
    private Result<RexWallColumns.Wall> BuildColumns(RexBinary rex, RexWallSyncPlan plan, CancellationToken cancellationToken)
    {
        var found = FindSessionId(rex, plan.SessionName, cancellationToken);
        if (found.IsError)
        {
            return found.Error;
        }

        return plan.TmuxPanes.Count > 0
            ? _columns.Build(rex, plan, found.Value, cancellationToken)
            : new RexWallColumns.Wall(found.Value, [], []);
    }

    // why: an answer that can't be read is not "no wall": that would make a second session with the same label
    private Result<string?> FindSessionId(RexBinary rex, string label, CancellationToken cancellationToken)
    {
        var unread = Unavailable("`rex ls --json` gave no session list");
        if (_cli.Call(rex, RexWallArgv.ListSessions(), standardInput: null, cancellationToken) is not { } json)
        {
            return unread;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.TryGetProperty("sessions", out var sessions) && sessions.ValueKind == JsonValueKind.Array
                ? Results.Success(SessionLabelled(sessions, label))
                : unread;
        }
        catch (JsonException)
        {
            return unread;
        }
    }

    private static string? SessionLabelled(JsonElement sessions, string label)
    {
        foreach (var entry in sessions.EnumerateArray())
        {
            if (entry.TryGetProperty("label", out var l) && string.Equals(l.GetString(), label, StringComparison.OrdinalIgnoreCase)
                && entry.TryGetProperty("session_id", out var id) && id.GetString() is { } sid && RexBlockId.IsValid(sid))
            {
                return sid;
            }
        }

        return null;
    }

    private static Error? ValidatePlan(RexWallSyncPlan plan)
    {
        if (!RexBlockId.IsValid(plan.SessionName))
        {
            return SindriErrors.InvalidInput.With($"invalid Rex session name '{plan.SessionName}'");
        }

        if (string.IsNullOrWhiteSpace(plan.Cwd) || plan.Cwd.StartsWith('-'))
        {
            return SindriErrors.InvalidInput.With("invalid working directory for Rex wall sync");
        }

        return plan.TmuxPanes.Select(ValidateTmuxPane).FirstOrDefault(static e => e is not null)
            ?? plan.ExternalRexPanes.Select(ValidateExternalPane).FirstOrDefault(static e => e is not null);
    }

    private static Error? ValidateTmuxPane(RexWallPane pane) =>
        !RexBlockId.IsValid(pane.TmuxSession)
            ? SindriErrors.InvalidInput.With($"invalid tmux session id '{pane.TmuxSession}'")
            : pane.TmuxSocket is { Length: > 0 } socket && !ValidSocket(socket)
                ? SindriErrors.InvalidInput.With($"invalid tmux socket '{socket}'")
                : pane.Cwd is not null && (string.IsNullOrWhiteSpace(pane.Cwd) || pane.Cwd.StartsWith('-'))
                    ? SindriErrors.InvalidInput.With("invalid working directory for Rex wall pane")
                    : null;

    private static Error? ValidateExternalPane(RexWallPane pane) =>
        !RexBlockId.IsValid(pane.RexBlock)
            ? SindriErrors.InvalidInput.With($"invalid Rex block id '{pane.RexBlock}'")
            : null;

    private static bool ValidSocket(string socket) =>
        socket.StartsWith('/')
            ? !socket.Split('/').Contains("..", StringComparer.Ordinal)
            : RexBlockId.IsValid(socket);

    private static Error Unavailable(string why) => SindriErrors.RexUnavailable.With($"{why} (fix: open the Rex app and ensure `rex` is on PATH)");
}
