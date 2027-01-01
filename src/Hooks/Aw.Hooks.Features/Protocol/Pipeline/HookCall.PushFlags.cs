namespace Aw.Hooks.Features.Protocol.Pipeline;

internal sealed partial class HookCall
{
    private sealed class PushFlags
    {
        private static readonly string[] _values = ["repo", "push-option", "receive-pack", "recurse-submodules"];
        private bool _end;
        private bool _skip;
        private bool _tags;
        private bool _other;

        internal bool AllBranches { get; private set; }
        internal bool TagsOnly => _tags && !_other;

        internal bool Consume(string w)
        {
            if (_skip)
            {
                _skip = false;
                return true;
            }

            if (_end || !w.StartsWith('-'))
            {
                return false;
            }

            if (w == "--")
            {
                _end = true;
            }
            else if (w == "--tags")
            {
                _tags = true;
            }
            else if (!Tokens.OneOf(w, "-q", "--quiet", "-v", "--verbose", "--porcelain", "--dry-run", "-n",
                "--no-verify", "--verify", "--atomic", "--no-atomic", "--force-with-lease", "--no-force-with-lease", "--force-if-includes",
                "--thin", "--no-thin", "--progress", "--no-progress", "--ipv4", "--ipv6", "-4", "-6"))
            {
                _other = true;
                ReadOption(w);
            }

            return true;
        }

        private void ReadOption(string word)
        {
            if (!word.StartsWith("--", StringComparison.Ordinal) || word.Contains('=', StringComparison.Ordinal))
            {
                _skip = Matches(word, "^-[vqnfdu46]*o$");
                return;
            }

            var option = word[2..];
            AllBranches = "branches".StartsWith(option, StringComparison.Ordinal) || "mirror".StartsWith(option, StringComparison.Ordinal)
                || (option.Length >= 2 && "all".StartsWith(option, StringComparison.Ordinal));
            _skip = "exec".StartsWith(option, StringComparison.Ordinal)
                || (option.Length >= 2 && _values.Any(s => s.StartsWith(option, StringComparison.Ordinal)));
        }
    }
}
