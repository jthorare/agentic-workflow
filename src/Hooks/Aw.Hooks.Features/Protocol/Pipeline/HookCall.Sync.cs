using System.Globalization;
using Aw.Hooks.Core.Model;

namespace Aw.Hooks.Features.Protocol.Pipeline;

internal sealed partial class HookCall
{
    private async Task SyncProblems()
    {
        var prefix = State + "/retry-guard/" + Sid;
        var marker = prefix + ".synced";
        if (Files.Exists(prefix + ".json") || Files.HasProblem(State + "/problem-feed", Sid))
        {
            _ = Files.Save(marker, "");
            var status = await Sync(resolve: false).ConfigureAwait(false);
            if (status.ExitCode != 0)
            {
                _ = Fail(string.Create(CultureInfo.InvariantCulture, $"problem-sync-exit-{status.ExitCode}"));
            }

            return;
        }

        if (Files.Read(marker) is not { } count)
        {
            return;
        }

        var tries = int.TryParse(count.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n <= 999999 ? n : 0;
        if (tries < 5)
        {
            var result = await Sync(resolve: true).ConfigureAwait(false);
            RecordSync(marker, result, tries + 1);
        }
    }

    private void RecordSync(string marker, ProcessRunResult result, int attempt)
    {
        if (result.ExitCode == 0 && result.Stdout.StartsWith('{'))
        {
            Files.Remove(marker);
            if (Files.Exists(marker))
            {
                _ = Fail("problem-sync-marker-stuck");
            }

            return;
        }

        _ = Files.Save(marker, attempt.ToString(CultureInfo.InvariantCulture) + "\n");
        var why = result.ExitCode == 0 ? "not-run" : string.Create(CultureInfo.InvariantCulture, $"exit-{result.ExitCode}");
        _ = Fail(attempt == 5 ? "problem-sync-gave-up-" + why : "problem-sync-" + why);
    }

    internal static int SyncBudget(string value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var ms) && ms > 0 ? ms : 10000;

    private async Task<ProcessRunResult> Sync(bool resolve)
    {
        string[] args = ["problem-sync", "--session", Sid];
        var budget = SyncBudget(Env("AW_META_PROBLEM_SYNC_BUDGET_MS"));
        var result = await Run(MetaBin, resolve ? [.. args, "--json"] : args, ms: budget,
            env: new Dictionary<string, string?>(StringComparer.Ordinal) { ["AW_LOG_LEVEL"] = "none" }).ConfigureAwait(false);
        // Legacy logs distinguish the shell watchdog's SIGKILL from timeout(1)'s status.
        return result.TimedOut && !Files.Executable("timeout") ? result with { ExitCode = 137 } : result;
    }
}
