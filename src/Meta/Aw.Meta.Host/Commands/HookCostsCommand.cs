using System.Globalization;
using Aw.Meta.Core.HookCosts;
using Aw.Meta.Core.Watch;
using Aw.Meta.Features.HookCosts;

namespace Aw.Meta.Host.Commands;

/// <summary>
/// The 'hook-costs' command: what the hooks cost per provider and hook (calls, p50 and p95 wall time, "killed" for the calls the
/// hook's watchdog ended, bytes, exit codes, and "skip:N" for the calls the budget skip answered instead of the hook), read from
/// the per-session records, then where they stand against the budgets. Advisory: exit 0, 2 on a bad option. Needs no team.
/// </summary>
internal static class HookCostsCommand
{
    private const string Usage = "hook-costs [--session S] [--since D] [--top N] [--json]";

    internal static CommandEntry Entry { get; } = new(
        "hook-costs",
        new CommandSpec(Usage, [], ["session", "since", "top"], []),
        NeedsConfig: false,   // the records are the box's, not a team's
        Run);

    private static Task<int> Run(CommandContext context)
    {
        TimeSpan? since = null;
        int? top = null;
        if (context.Line["session"] is { } session && !HookCostSession.IsValid(session))
        {
            return Task.FromResult(CommandOutput.Usage(context.Io, "--session takes a session id (letters, digits, '.', '_' and '-') or _nosid", Usage));
        }

        if (context.Line["since"] is { } text)
        {
            if (!WatchDuration.TryParse(text, out var window))
            {
                return Task.FromResult(CommandOutput.Usage(context.Io, "--since takes a duration such as 90m, 12h or 48h", Usage));
            }

            since = window;
        }

        if (context.Line["top"] is { } count)
        {
            if (!int.TryParse(count, NumberStyles.None, CultureInfo.InvariantCulture, out var rows) || rows <= 0)
            {
                return Task.FromResult(CommandOutput.Usage(context.Io, $"--top needs a whole number of 1 or more, got '{count}'", Usage));
            }

            top = rows;
        }

        return CommandOutput.Call<HookCostsRequest, HookCostsResponse>(context, new HookCostsRequest(context.Line["session"], since, top), Text);
    }

    private static string Text(HookCostsResponse response) =>
        string.Join(
            Environment.NewLine,
            [
                string.Create(CultureInfo.InvariantCulture, $"hook costs: {response.Records} records in {response.Sessions} session files; skipped lines: {response.Skipped.CutOff} cut off, {response.Skipped.Oversize} over 4 KiB, {response.Skipped.Invalid} invalid"),
                .. response.Rows.Count == 0 ? Array.Empty<string>() : [$"{"provider",-8} {"hook",-24} {"calls",6} {"p50 ms",10} {"p95 ms",10} {"total ms",10} {"untimed",7} {"killed",6} {"out B",10} {"err B",10}  rc"],
                .. response.Rows.Select(Row),
                .. response.Over.Select(static o => $"over budget: session {o.Session} {o.Hook} {o.Key} {Number(o.Value)} > {Number(o.Limit)} (set {HookBudgetKeys.Variable(o.Hook, o.Key)}){(o.Skipped ? $" [skipped: hooks.{o.Hook}.enforce is skip]" : o.Flag ? string.Empty : o.FlagHeldBy is { } holder ? $" [no flag: the file name {o.Session}.{o.Hook} belongs to {holder}]" : " [must always run: no flag]")}"),
                .. response.Notices.Select(static n => $"NOTICE {n.Text}"),
            ]);

    private static string Row(HookCostRow row) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{row.Provider,-8} {row.Hook,-24} {row.Calls,6} {Millis(row.P50Ms),10} {Millis(row.P95Ms),10} {Millis(row.TotalMs),10} {row.UnknownTime,7} {row.WatchdogKills,6} {row.OutBytes,10} {row.ErrBytes,10}  {string.Join(' ', row.Rc.Select(static c => $"{(c.Rc is { } rc ? Number(rc) : "?")}:{Number(c.Calls)}").Concat(row.BudgetSkips > 0 ? [$"skip:{Number(row.BudgetSkips)}"] : []))}");

    private static string Millis(double? value) => value is { } millis ? millis.ToString("0.0", CultureInfo.InvariantCulture) : "-";

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
}
