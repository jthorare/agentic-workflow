using System.Text.Json.Nodes;
using Aw.Hooks.Core.Model;

namespace Aw.Hooks.Features.Protocol.Pipeline;

internal sealed partial class HookCall
{

    internal async Task<HookDecision> External()
    {
        if (Env("AW_META_TEAM").Length > 0 && Env("AW_META_LANE").Length > 0)
        {
            return Allow;
        }

        var shell = Tool == "Bash" && Matches(Command, @"\bgh\s+pr\s+(merge|comment|review)\b");
        if (!shell && !Matches(Tool, @"^mcp__(?:claude_ai_)?(?:[Ll]inear__(?:save|create|delete)_|[Ss]lack__slack_send_)"))
        {
            return Allow;
        }

        if (Sid.Length == 0)
        {
            return Fail("session-id-missing");
        }

        var file = Sessions + "/" + Sid + ".json";
        if (!Files.Exists(file))
        {
            return Allow;
        }

        var session = Parse(Files.Read(file));
        if (session == null)
        {
            return Fail("session-state-unreadable");
        }

        if (Field(session, "auto_continued_at").Length == 0)
        {
            return Allow;
        }

        return await CheckException(shell).ConfigureAwait(false);
    }

    private async Task<HookDecision> CheckException(bool shell)
    {
        const string Reason = "This turn auto-continued without the user — external writes "
            + "(merge/PR comments/reviews/Linear/Slack) need the user's own turn first.";
        if (!shell)
        {
            return Block(Reason);
        }

        string why;
        try
        {
            why = await ExceptionReason().ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!_ct.IsCancellationRequested && !HostTerminated)
        {
            _ = Fail("timeout");
            return Block($"{Reason} Git timed out before it could verify the exception.");
        }

        return why.Length == 0 ? Allow : Block($"{Reason} The repo's exception (.agentic-workflow/hooks.json) doesn't cover this command: {why}. "
            + "The right form: gh pr merge 123 --squash -R owner/name.");
    }

    private async Task<string> ExceptionReason()
    {
        var calls = GhCalls.Read(Command);
        var targets = calls.Found.Select(static c => c.Repo).Distinct(StringComparer.Ordinal).ToList();
        var cause = calls.Refusal.Length > 0 ? calls.Refusal : targets.Count switch { 0 => "wrapped", 1 => "", _ => "repo" };
        if (cause.Length > 0)
        {
            return Why(cause);
        }

        // gh reads -R owner/name on the host GH_HOST names. Set in the command, the hook can't follow it.
        if (Command.Contains("GH_HOST", StringComparison.Ordinal))
        {
            return "it sets GH_HOST";
        }

        if (Env("GH_HOST", "github.com") != "github.com")
        {
            return "GH_HOST names another host";
        }

        return Cwd.StartsWith('/')   // never the hook's own folder: it may be another checkout
            ? await RemoteReason(targets[0], calls.Found.Select(static c => "gh pr " + c.Verb).ToHashSet(StringComparer.Ordinal)).ConfigureAwait(false)
            : "the tool didn't say which folder the session is in";
    }

    private static string Why(string cause) => cause switch
    {
        "norepo" => "it names no repo",
        "never" => "--admin, --auto and --disable-auto are never open",
        "dynamic" => "the call holds a variable, $(...), a backtick, a glob or arithmetic; write the values out, and put long text in a file for --body-file",
        "redirect" => "the call holds a redirect to something other than a plain file name",
        "comment" => "the call holds a # after a command; leave the comment out",
        "heredoc" => "the call holds a heredoc; write the file in an earlier call, then pass --body-file",
        "repo" => "a call may name one repo only, as owner/name or a github.com link",
        "flag" => "it has a flag the hook doesn't know, a flag without its value, or a second pull request",
        "quote" => "a quote is not closed",
        _ => "gh is not the first word of its command: it is in a loop, an if, timeout, bash -c or quoted text",
    };

    private async Task<string> RemoteReason(string target, HashSet<string> verbs)
    {
        var found = false;
        var fetch = "";
        var remotes = await Git("remote").ConfigureAwait(false);
        foreach (var remote in remotes.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            if (GitHub(await Git("remote", "get-url", remote).ConfigureAwait(false)) != target)
            {
                continue;
            }

            var reference = await RemoteBase(remote).ConfigureAwait(false);
            if (reference.Length == 0) { fetch = remote; continue; }
            var json = await Git("show", reference + ":.agentic-workflow/hooks.json").ConfigureAwait(false);
            var config = Parse(json);
            if (!Permitted(config, target, verbs))
            {
                return $"hooks.json on {reference[13..]}, as last fetched, doesn't allow it for {target}; if it was added since, run: git fetch {remote}";
            }

            found = true;
        }

        if (found)
        {
            return "";
        }

        var owner = target.Split('/')[0];
        return fetch.Length > 0 ? $"the remote {fetch} was never fetched; run: git fetch {fetch}"
            : $"no remote of this checkout points at {target}; if that is the new address of this repo, run: "
                + $"git remote add {owner} https://github.com/{target}.git, then git fetch {owner}";
    }

    private static bool Permitted(JsonObject? config, string target, HashSet<string> verbs) =>
        Number(config, "version") == 1 && config?["externalWriteGuard"] is JsonObject guard
        && string.Equals(Field(guard, "repo"), target, StringComparison.OrdinalIgnoreCase)
        && guard["allowUnattended"] is JsonArray allowed && verbs.IsSubsetOf(allowed.Select(x => x?.ToString() ?? ""));

    private async Task<string> RemoteBase(string remote)
    {
        var prefix = $"refs/remotes/{remote}/";
        var head = await Git("symbolic-ref", "-q", prefix + "HEAD").ConfigureAwait(false);
        var reference = "";
        foreach (var candidate in new[] { head, prefix + "main", prefix + "master" })
        {
            if (!candidate.StartsWith(prefix, StringComparison.Ordinal))
            {
                continue;
            }

            if ((await Git("show-ref", "--verify", candidate).ConfigureAwait(false)).Length == 0)
            {
                continue;
            }

            reference = candidate;
            break;
        }
        return reference;
    }
}
