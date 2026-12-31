using System.Text.RegularExpressions;
using Aw.Hooks.Core.Model;

namespace Aw.Hooks.Features.Protocol.Pipeline;

internal sealed partial class HookCall
{

    private string Resolve(string dir, string path)
    {
        var expanded = Regex.Replace(path, @"^(~|\$HOME|\$\{HOME\})(?=/|$)", _ => Home, RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, TimeSpan.FromMilliseconds(100));
        return expanded.StartsWith('/') ? expanded : dir + "/" + expanded;
    }

    private IEnumerable<(string[] Words, string Dir, string GitDir)> GitCommands()
    {
        var scope = new ShellScope(Cwd);
        var stack = new Stack<ShellScope>();
        foreach (var (w, end) in ShellWords.Executed(Command))
        {
            if (w.Length > 0 && Tokens.OneOf(w[0], "git", "clove"))
            {
                foreach (var d in scope.Candidates())
                {
                    yield return GitArgs(w, d);
                }
            }
            else if (scope.ChangesDirectory(w, end))
            {
                UpdateScope(scope, w, end);
            }

            scope.Finish(end);
            if (end == "(")
            {
                stack.Push(scope);
                scope = scope.Copy();
            }
            if (end == ")" && stack.TryPop(out var outer))
            {
                scope = outer;
            }
        }
    }

    private sealed class ShellScope(string cwd)
    {
        internal List<string> Dirs { get; init; } = [cwd];
        internal HashSet<string> Seen { get; init; } = new(StringComparer.Ordinal) { cwd };
        internal string Previous { get; private set; } = "";
        internal string? Fallback { get; set; }
        internal void Finish(string end)
        {
            if (end != "&&" && Fallback != null)
            {
                Dirs[0] = Fallback;
                Fallback = null;
            }
            Previous = end;
        }
        internal bool Lost { get; set; }
        internal IEnumerable<string> Candidates() => Lost ? Seen : Dirs.Take(1);
        internal ShellScope Copy() => new(Dirs[0]) { Dirs = [.. Dirs], Seen = new(Seen, StringComparer.Ordinal), Lost = Lost };
        internal bool ChangesDirectory(string[] w, string end) =>
            w.Length > 0 && Tokens.OneOf(w[0], "cd", "pushd", "popd", "dirs") && !Tokens.OneOf(end, "|", "&") && Previous != "|";
    }

    private void UpdateScope(ShellScope scope, string[] words, string end)
    {
        var arg = words.Skip(1).FirstOrDefault(x => !Tokens.OneOf(x, "-P", "-L", "--", "-n")) ?? "~";
        var path = Resolve(scope.Dirs[0], arg);
        if (scope.Lost && !arg.StartsWith('/') && scope.Seen.Count < 64)
        {
            scope.Seen.UnionWith([.. scope.Seen.Select(d => Resolve(d, arg))]);
        }

        if (end == "&&" && !Files.Exists(path))
        {
            scope.Fallback ??= scope.Dirs[0];
        }

        scope.Lost = ChangeDir(scope.Dirs, words, (arg, path), end, scope.Lost) || scope.Previous == "||" || (scope.Previous == "&&" && end != "&&");
        _ = scope.Seen.Add(scope.Dirs[0]);
    }

    private bool ChangeDir(List<string> dirs, string[] words, (string Arg, string Path) target, string end, bool lost)
    {
        var (arg, path) = target;
        if (words[0] != "cd" && ChangeStack(dirs, words, arg, path, lost) is { } changed)
        {
            return changed;
        }

        if (arg == "-" || path.Contains('$', StringComparison.Ordinal) || path.Contains('`', StringComparison.Ordinal))
        {
            return true;
        }

        if (arg.Length == 0 || (!Files.Exists(path) && end != "&&"))
        {
            return lost;
        }

        dirs[0] = path;
        return !arg.StartsWith('/') && lost;
    }

    private static bool? ChangeStack(List<string> dirs, string[] words, string arg, string path, bool lost)
    {
        if (words[0] == "dirs") { if (words.Contains("-c", StringComparer.Ordinal)) { dirs.RemoveRange(1, dirs.Count - 1); } return lost; }
        if (words[0] == "popd")
        {
            if (words.Contains("-n", StringComparer.Ordinal) || arg.StartsWith('+'))
            {
                return true;
            }

            if (dirs.Count > 1)
            {
                dirs.RemoveAt(0);
            }

            return lost;
        }
        return PushDirectory(dirs, words, arg, path, lost);
    }

    private static bool? PushDirectory(List<string> dirs, string[] words, string arg, string path, bool lost)
    {
        if (words.Length == 1 || Matches(arg, @"^[+-]\d+$"))
        {
            return true;
        }

        if (words.Contains("-n", StringComparer.Ordinal))
        {
            dirs.Insert(1, path);
            return lost;
        }

        dirs.Insert(0, dirs[0]);
        return null;
    }

    private (string[], string, string) GitArgs(string[] words, string dir)
    {
        var gd = "";
        var i = 1;
        while (i < words.Length && words[i].StartsWith('-'))
        {
            var w = words[i++];
            if (Tokens.OneOf(w, "-C", "-c", "--git-dir", "--work-tree", "--namespace", "--config-env", "--super-prefix", "--attr-source"))
            {
                if (i >= words.Length)
                {
                    break;
                }

                var value = words[i++];
                if (w == "-C")
                {
                    dir = Resolve(dir, value);
                }

                if (w == "--git-dir")
                {
                    gd = value;
                }
            }
            else if (w.StartsWith("-C", StringComparison.Ordinal))
            {
                dir = Resolve(dir, w[2..]);
            }
            else if (w.StartsWith("--git-dir=", StringComparison.Ordinal))
            {
                gd = w[10..];
            }
        }
        return ([words[0], .. words[i..]], dir, gd.Contains('$', StringComparison.Ordinal) ? "" : gd);
    }

    internal async Task<HookDecision> Push()
    {
        if (!Command.Contains("push", StringComparison.Ordinal))
        {
            return Allow;
        }

        foreach (var (w, dir, gd) in GitCommands())
        {
            if (!Tokens.Starts(w, "git", "push"))
            {
                continue;
            }

            var target = PushTarget(w);
            if (target == "other")
            {
                continue;
            }

            if (target == "head")
            {
                var branch = gd.Length == 0 ? await Git("-C", dir, "branch", "--show-current").ConfigureAwait(false)
                    : await Git("--git-dir", Resolve(dir, gd), "branch", "--show-current").ConfigureAwait(false);
                if (!Tokens.OneOf(branch, "main", "master"))
                {
                    continue;
                }
            }
            return Block("BLOCKED: Pushing directly to main/master is not allowed.\nSuggestion: Create a feature branch and open a pull request instead.");
        }
        return Allow;
    }

    private static string PushTarget(string[] words)
    {
        var flags = new PushFlags();
        var pos = 0;
        var head = false;
        foreach (var word in words.Skip(2))
        {
            if (flags.Consume(word))
            {
                if (flags.AllBranches)
                {
                    return "main";
                }

                continue;
            }

            var target = RefTarget(word.TrimStart('+'), ++pos);
            if (target == "main")
            {
                return target;
            }

            head |= target == "head";
        }

        return head || (pos <= 1 && !flags.TagsOnly) ? "head" : "other";
    }

    private static string RefTarget(string word, int position)
    {
        if (Tokens.OneOf(word, ":", "main", "master"))
        {
            return "main";
        }

        if (position == 1)
        {
            return "remote";
        }

        var dest = word[(word.IndexOf(':', StringComparison.Ordinal) + 1)..];
        if (dest.StartsWith("refs/", StringComparison.Ordinal))
        {
            dest = dest[5..];
        }

        if (dest.StartsWith("tags/", StringComparison.Ordinal))
        {
            return "tag";
        }

        if (dest.StartsWith("heads/", StringComparison.Ordinal))
        {
            dest = dest[6..];
        }

        if (dest.Contains('*', StringComparison.Ordinal) || Tokens.OneOf(dest, "main", "master"))
        {
            return "main";
        }

        return Tokens.OneOf(dest, "HEAD", "@", "") ? "head" : "other";
    }
}
