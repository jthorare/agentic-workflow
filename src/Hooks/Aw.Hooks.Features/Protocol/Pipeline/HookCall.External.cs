using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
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
        if (Env("GH_HOST", "github.com") != "github.com" || Command.Contains("GH_HOST", StringComparison.Ordinal))
        {
            return "GH_HOST names another host";
        }

        if (!Cwd.StartsWith('/'))
        {
            return "the tool didn't say which folder the session is in";
        }

        if (Matches(Command, @"--(admin|auto|disable-auto)\b"))
        {
            return "--admin, --auto and --disable-auto are never open";
        }

        if (Matches(Command, @"[`$*?{}\[()]"))
        {
            return "the call holds a variable, substitution or a glob";
        }

        if (Matches(Command, @"<<"))
        {
            return "the call holds a heredoc";
        }

        if (Matches(Command, @"\s#"))
        {
            return "the call holds a # after a command";
        }

        if (Matches(Command, @"[<>]\s*['""\\]"))
        {
            return "a redirect to something other than a plain file name";
        }

        return await CheckCommands().ConfigureAwait(false);
    }

    private async Task<string> CheckCommands()
    {
        var verbs = new HashSet<string>(StringComparer.Ordinal);
        var target = "";
        foreach (var (words, _) in ShellWords.Commands(Command))
        {
            if (!IsPrCommand(words))
            {
                if (Matches(string.Join(' ', words), @"\bgh\b|^(if|for|while|until|do|then|else|case)\b"))
                {
                    return "gh is not the first word of its command";
                }

                continue;
            }
            var repo = Target(words);
            if (repo.Length == 0)
            {
                return "it names no repo or has a flag the hook doesn't know";
            }

            if (target.Length > 0 && target != repo)
            {
                return "a call may name one repo only";
            }

            target = repo;
            _ = verbs.Add("gh pr " + words[2]);
        }
        return verbs.Count == 0 ? "it names no repo" : await RemoteReason(target, verbs).ConfigureAwait(false);
    }

    private static bool IsPrCommand(string[] words) =>
        words.Length >= 3 && Tokens.Starts(words, "gh", "pr") && Tokens.OneOf(words[2], "merge", "comment", "review");

    private static string Target(string[] words)
    {
        var repo = "";
        var position = 0;
        for (var i = 3; i < words.Length; i++)
        {
            var w = words[i];
            string value;
            var slug = w.StartsWith('-') ? ReadOption(words, ref i) : PositionalTarget(w, ++position);
            if (slug == null)
            {
                return "";
            }
            if (slug.Length == 0)
            {
                continue;
            }
            value = slug;
            var name = Regex.Replace(value, @"^(?:https?://)?github\.com/", "",
                RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)).ToLowerInvariant();
            if (!Matches(name, @"^[a-z0-9_.-]+/[a-z0-9_.-]+$") || (repo.Length > 0 && name != repo))
            {
                return "";
            }

            repo = name;
        }
        return repo;
    }

    private static string? PositionalTarget(string w, int position)
    {
        if (position > 1)
        {
            return null;
        }

        if (!w.Contains("://", StringComparison.Ordinal))
        {
            return "";
        }

        var match = Regex.Match(w, @"^https?://github\.com/(?<slug>[\w.-]+/[\w.-]+)/pull/\d+",
            RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, TimeSpan.FromMilliseconds(100));
        return match.Success ? match.Groups["slug"].Value : null;
    }

    private static bool TakesValue(string verb, string flag) =>
        Matches(flag, @"^(-[bFR]|--(body|body-file|repo))$")
        || (verb == "merge" && Matches(flag, @"^(-[At]|--(author-email|match-head-commit|subject))$"))
        || (verb == "comment" && flag == "--attach");

    // null rejects a malformed command. An empty value skips an unrelated option.
    private static string? ReadOption(string[] words, ref int i)
    {
        var w = words[i];
        var flag = w.Split('=')[0];
        if (BooleanFlag(words[2], flag))
        {
            return "";
        }

        if (!w.StartsWith("--", StringComparison.Ordinal) && w.Length > 2)
        {
            flag = w[..2];
        }

        if (!TakesValue(words[2], flag))
        {
            return null;
        }

        var value = w.Length > flag.Length ? w[flag.Length..].TrimStart('=') : ++i < words.Length ? words[i] : "";
        if (value.Length == 0)
        {
            return null;
        }

        return Tokens.OneOf(flag, "-R", "--repo") ? value : "";
    }

    private static bool BooleanFlag(string verb, string flag) => verb switch
    {
        "merge" => Matches(flag, "^(-[dmrs]+|--(delete-branch|merge|rebase|squash))$"),
        "review" => Matches(flag, "^(-[acr]+|--(approve|comment|request-changes))$"),
        "comment" => Matches(flag, "^(-[ew]+|--(create-if-none|delete-last|edit-last|editor|web|yes))$"),
        _ => false,
    };

    private async Task<string> RemoteReason(string target, HashSet<string> verbs)
    {
        var found = false;
        var reason = $"no remote of this checkout points at {target}";
        var remotes = await Git("remote").ConfigureAwait(false);
        foreach (var remote in remotes.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            if (GitHub(await Git("remote", "get-url", remote).ConfigureAwait(false)) != target)
            {
                continue;
            }

            var reference = await RemoteBase(remote).ConfigureAwait(false);
            if (reference.Length == 0) { reason = $"the remote {remote} was never fetched. Run git fetch {remote}"; continue; }
            var json = await Git("show", reference + ":.agentic-workflow/hooks.json").ConfigureAwait(false);
            var config = Parse(json);
            if (!Permitted(config, target, verbs))
            {
                return $"hooks.json on {reference[13..]}, as last fetched, doesn't allow it for {target}. Run git fetch {remote}";
            }

            found = true;
        }
        return found ? "" : reason;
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
