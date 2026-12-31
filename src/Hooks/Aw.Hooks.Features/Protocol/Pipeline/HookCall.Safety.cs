using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Aw.Hooks.Core.Model;

namespace Aw.Hooks.Features.Protocol.Pipeline;

internal sealed partial class HookCall
{

    internal HookDecision Destructive()
    {
        if (Command.Length == 0)
        {
            return Fail("field-missing");
        }

        if (!Command.Contains("rm", StringComparison.Ordinal) && !Command.Contains("git", StringComparison.Ordinal))
        {
            return Allow;
        }

        var raw = Matches(Command, @"\b(?:(?:ba|z|da|k)?sh\s+(?:-\w+\s+)*-\w*c\b|eval\b)");
        foreach (var (Words, _) in ShellWords.Commands(Command, blankQuotes: !raw))
        {
            if (DangerousCommand(string.Join(' ', Words)) is { } denial)
            {
                return denial;
            }
        }
        return Allow;
    }

    private static HookDecision? DangerousCommand(string s)
    {
        var force = Matches(s, @"\s-(?:[a-zA-Z]*f|-force)");
        if (force && Matches(s, @"\brm\b") && Matches(s, @"\s-(?:[a-zA-Z]*r|-recursive)"))
        {
            return Block("BLOCKED: rm -rf is destructive and irreversible.\nSuggestion: Use 'trash' or 'mv' to a backup location instead.");
        }

        if (Matches(s, @"\bgit reset --hard\b"))
        {
            return Block("BLOCKED: git reset --hard discards all uncommitted changes.\n"
                + "Suggestion: Use 'git stash' to save changes, or 'git reset --soft' to unstage.");
        }

        if (Matches(s, @"\bgit push .*--force(\s|$)"))
        {
            return Block("BLOCKED: git push --force can overwrite remote history.\n"
                + "Suggestion: Use 'git push --force-with-lease' for safer force pushes, or create a PR.");
        }

        if (Matches(s, @"\bgit checkout (?:-- )?\.$"))
        {
            return Block("BLOCKED: git checkout . discards all unstaged changes.\nSuggestion: Use 'git stash' to save changes, or checkout specific files.");
        }

        if (Matches(s, @"\bgit restore (?:-- )?\.$"))
        {
            return Block("BLOCKED: git restore . discards all unstaged changes.\nSuggestion: Use 'git stash' to save changes, or restore specific files.");
        }

        if (force && Matches(s, @"\bgit clean\b"))
        {
            return Block("BLOCKED: git clean -f permanently deletes untracked files.\n"
                + "Suggestion: Use 'git clean -n' (dry run) first to preview what would be deleted.");
        }
        return null;
    }

    internal HookDecision Secrets()
    {
        if (Command.Length == 0)
        {
            return Fail("field-missing");
        }

        if (Matches(Command, @"A(KIA|SIA)[0-9A-Z]{16}"))
        {
            return Block("BLOCKED: Detected what appears to be an AWS access key.\n"
                + "Suggestion: Store AWS credentials in ~/.aws/credentials or use environment variables from .env files.");
        }

        if (Matches(Command, @"(gh[posur]_[A-Za-z0-9_]{36,}|github_pat_[A-Za-z0-9_]{22,})"))
        {
            return Block("BLOCKED: Detected what appears to be a GitHub token.\n"
                + "Suggestion: Use 'gh auth login' or store tokens in .env files, not in commands.");
        }

        if (Matches(Command, @"curl\s+.*(-H|--header)\s+.*[Bb]earer\s+[A-Za-z0-9._/+=-]{20,}"))
        {
            return Block("BLOCKED: Detected a Bearer token in a curl command.\n"
                + "Suggestion: Store tokens in environment variables and reference them as $TOKEN.");
        }

        if (Matches(Command, @"(?i)(API_KEY|SECRET|TOKEN|PASSWORD|PRIVATE_KEY|ACCESS_KEY|SECRET_KEY)\s*=\s*['""]?[A-Za-z0-9+/=_.,-]{20,}"))
        {
            return Block("BLOCKED: Detected a secret being assigned in a command.\n"
                + "Suggestion: Store secrets in .env files or a secrets manager, not inline in commands.");
        }

        return Allow;
    }

    internal HookDecision Rewrite()
    {
        if (!_event.RewriteAllowed
            || !Matches(Command, @"^(git (status|log|diff|push|show)|vitest run|npm (run )?test|(?:npx )?(tsc|eslint)(?:\s|$)|cargo (test|build)|next build)")
            || !Files.Executable("rtk"))
        {
            return Allow;
        }

        var cmd = Command.StartsWith("npx ", StringComparison.Ordinal) ? Command[4..] : Command;
        if (cmd.StartsWith("eslint", StringComparison.Ordinal))
        {
            cmd = "lint" + cmd[6..];
        }

        if (cmd.StartsWith("npm run test", StringComparison.Ordinal))
        {
            cmd = "npm test" + cmd[12..];
        }

        return Allow with { UpdatedCommand = "rtk " + cmd };
    }

    private bool RawWorktreeAllowed() => Env("AW_ALLOW_RAW_WORKTREE") == "1" || Env("AW_ALLOW_GIT_WORKTREE_ADD") == "1";

    internal async Task<HookDecision> Worktree()
    {
        if (RawWorktreeAllowed())
        {
            return Allow;
        }

        const string Denial = "BLOCKED: Use sindri worktree create <branch> --json (MCP worktree_create) "
            + "instead of raw worktree creation or Agent isolation. Add --base <ref> (MCP `base`), "
            + "or --base \"$(git rev-parse HEAD)\" for HEAD. Run ./setup.sh if --base is unavailable.";
        if (Tool == "EnterWorktree")
        {
            return Field(Args, "path").Length == 0 && Profiled(Cwd) ? Block(Denial) : Allow;
        }

        if (Tool == "Agent")
        {
            return Field(Args, "isolation") == "worktree" && Profiled(Cwd) ? Block(Denial) : Allow;
        }

        if (!Command.Contains("worktree", StringComparison.Ordinal) && !Command.Contains("clove", StringComparison.Ordinal))
        {
            return Allow;
        }

        return await CheckWorktreeCommands(Denial).ConfigureAwait(false);
    }

    private async Task<HookDecision> CheckWorktreeCommands(string denial)
    {
        foreach (var (Words, Dir, _) in GitCommands())
        {
            var add = Tokens.Starts(Words, "git", "worktree", "add");
            if (!add && !Tokens.Starts(Words, "clove", "new"))
            {
                continue;
            }

            if (Profiled(Dir))
            {
                return Block(denial);
            }

            if (add && Files.Executable("clove") && await CloveManaged(Dir).ConfigureAwait(false))
            {
                return Block("BLOCKED: Use clove new <branch> --json to create a worktree here.");
            }
        }
        return Allow;
    }

    private async Task<bool> CloveManaged(string directory)
    {
        var status = await Run("clove", ["-C", directory, "status", "--json"], ms: 400).ConfigureAwait(false);
        if (status.TimedOut)
        {
            // A later command in the same shell input can still target a profiled repo.
            _ = Fail(FailOpenCauses.Timeout);
            return false;
        }

        return status.ExitCode == 0 && Parse(status.Stdout)?["golden"] is JsonObject;
    }

    private bool Profiled(string path)
    {
        if (Env("AW_SINDRI_DISABLE") == "1")
        {
            return false;
        }

        var profile = Files.Read(Env("AW_SINDRI_PROFILE", Sindri + "/profile/profile.yaml"));
        if (profile is null)
        {
            return false;
        }

        var physical = Files.Physical(path).TrimEnd('/') + "/";
        return RepoPaths(profile).Any(p => physical.StartsWith(Files.Physical(p).TrimEnd('/') + "/", StringComparison.Ordinal));
    }

    private static IEnumerable<string> RepoLines(string yaml)
    {
        var repos = false;

        foreach (var line in yaml.Split('\n'))
        {
            var s = line.TrimStart();
            if (s.Length == 0 || s.StartsWith('#'))
            {
                continue;
            }

            if (s.Length == line.Length && !s.StartsWith('-'))
            {
                repos = s.StartsWith("repos:", StringComparison.Ordinal);
            }

            if (!repos)
            {
                continue;
            }

            yield return line;
        }
    }

    private static IEnumerable<string> RepoPaths(string yaml)
    {
        var indent = -1;
        foreach (var line in RepoLines(yaml))
        {
            var s = line.TrimStart();
            if (s.StartsWith("- ", StringComparison.Ordinal) && indent < 0)
            {
                indent = line.Length - s.Length;
            }

            if (indent < 0)
            {
                continue;
            }

            if (line.Length - s.Length == indent && s.StartsWith("- ", StringComparison.Ordinal))
            {
                s = s[2..].TrimStart();
            }
            else if (line.Length - s.Length != indent + 2)
            {
                continue;
            }

            var match = Regex.Match(s, @"^(?:\{(?:[^}]*?,)?\s*)?path:\s*(?:""(?<path>[^""]+)""|'(?<path>[^']+)'|(?<path>[^,}#]+))",
                RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, TimeSpan.FromMilliseconds(100));
            if (match.Success)
            {
                yield return match.Groups["path"].Value.Trim();
            }
        }
    }

}
