using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Aw.Hooks.Core.Model;

namespace Aw.Hooks.Features.Protocol.Pipeline;

internal sealed partial class HookCall
{

    internal async Task<HookDecision> GitContext()
    {
        var branch = await Git("branch", "--show-current").ConfigureAwait(false);
        var log = await Git("log", "--oneline", "-5").ConfigureAwait(false);
        var status = await Git("status", "--short").ConfigureAwait(false);
        var top = await Git("rev-parse", "--show-toplevel").ConfigureAwait(false);
        var text = $"=== Git Context ===\nBranch: {branch}\n\nRecent commits:\n{log}\n\nWorking tree status:\n{status}";
        if (top.Length == 0)
        {
            return Text(text);
        }

        if (Parse(Files.Read(top + "/.agentic-workflow/commands.json"))?["entries"] is JsonArray entries)
        {
            text += $"\n\nCommands: {entries.Count} in .agentic-workflow/commands.json; find one with: aw-commands search <words>";
        }

        foreach (var path in TeamNotes(top))
        {
            var stamp = Files.Stamp(path);
            if (stamp <= 0)
            {
                continue;
            }

            var min = (Now.ToUnixTimeSeconds() - stamp) / 60;
            var age = min < 60
                ? string.Create(CultureInfo.InvariantCulture, $"{min} min")
                : min < 1440
                ? string.Create(CultureInfo.InvariantCulture, $"{min / 60} h {min % 60} min")
                : string.Create(CultureInfo.InvariantCulture, $"{min / 1440} d");
            text += $"\n\nTeam handoff note: {path} (changed {age} ago)\nIf you lead this team, read it first and check it against git and GitHub.";
        }
        return Text(text);
    }

    private IEnumerable<string> TeamNotes(string top)
    {
        if (top.Length == 0 || State.Length == 0 || !Files.Exists(top + "/docs/teams/handoff.md"))
        {
            yield break;
        }

        foreach (var team in new[] { "linux", "mac", "work" })
        {
            var path = State + "/teams/" + team + "/handoff.md";
            if (Files.Exists(path))
            {
                yield return path;
            }
        }
    }

    internal async Task<HookDecision> Nudge()
    {
        if (Env("AW_SINDRI_CHILD").Length > 0)
        {
            return Allow;
        }

        var exe = Files.Executable("sindri") ? "sindri" : Home + "/.local/bin/sindri";
        if (!Files.Executable(exe) || (await Git("rev-parse", "--is-inside-work-tree").ConfigureAwait(false)).Length == 0)
        {
            return Allow;
        }

        var r = await Run(exe, ["repo", "status", "--nudge"], ms: Budget("AW_SINDRI_NUDGE_BUDGET_MS", 4000)).ConfigureAwait(false);
        if (r.TimedOut)
        {
            return Fail("timeout");
        }

        return r.ExitCode == 0 ? Text(r.Stdout.Split('\n')[0]) : Allow;
    }

    internal async Task<HookDecision> Tasks()
    {
        if (Env("AW_SINDRI_CHILD").Length > 0 || !Matches(Sid, "^[A-Za-z0-9-]+$"))
        {
            return Allow;
        }

        var dir = Sindri + "/fix-tasks";
        var ms = Budget("AW_SINDRI_TASKS_BUDGET_MS", 1500);
        var start = _runtime.Clock.GetTimestamp();
        var url = await Run("git", ["remote", "get-url", "origin"], ms: ms).ConfigureAwait(false);
        if (url.TimedOut)
        {
            return Fail("timeout");
        }

        var repo = GitHub(url.Stdout.Trim());
        if (repo.Length == 0)
        {
            return Allow;
        }

        ms -= (int)_runtime.Clock.GetElapsedTime(start).TotalMilliseconds;
        if (ms <= 0)
        {
            return Fail("timeout");
        }

        var branch = await Run("git", ["symbolic-ref", "--short", "-q", "HEAD"], ms: ms).ConfigureAwait(false);
        if (branch.TimedOut)
        {
            return Fail("timeout");
        }

        if (branch.ExitCode != 0 || branch.Stdout.Length == 0)
        {
            return Allow;
        }

        return NewTasks(dir, repo, branch.Stdout.Trim());
    }

    private HookDecision NewTasks(string dir, string repo, string branch)
    {
        var key = Hash(repo + ":" + branch);
        if (Parse(Files.Read(dir + "/" + key + ".json"))?["tasks"] is not JsonArray rows)
        {
            return Allow;
        }

        Files.PruneSeen();
        var path = dir + "/seen/" + Sid;
        using var lease = Files.Acquire(path + ".lock", 200);
        if (lease == null)
        {
            return Allow;
        }

        var seen = (Files.Read(path) ?? "").Split('\n').ToHashSet(StringComparer.Ordinal);
        var lines = new List<string>();
        foreach (var row in rows)
        {
            var item = Field(row, "item");
            var pr = Field(row, "pr");
            if (!Matches(item, "^ITM-[0-9a-f]{32}$") || !Matches(pr, "^[0-9]+$") || !seen.Add(item))
            {
                continue;
            }

            lines.Add($"Fix task {item} on #{pr} is waiting. `sindri review tasks` shows it.");
            _ = Files.Append(path, item);
        }
        return Text(string.Join('\n', lines));
    }

    private static string GitHub(string url)
    {
        var m = Regex.Match(url, @"^(?:https://|ssh://git@|git@)github\.com[:/](?<slug>[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+?)(?:\.git)?/?$",
            RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, TimeSpan.FromMilliseconds(100));
        return m.Groups["slug"].Value.ToLowerInvariant();
    }

}
