using Aw.Hooks.Core.Errors;
using Aw.Hooks.Core.Model;
using Aw.Kernel;

namespace Aw.Hooks.Features.Protocol;

/// <summary>
/// Parses 'aw-hook &lt;event&gt; --provider &lt;p&gt; [--sandbox] [--exclude csv] [--raw]' and
/// 'aw-hook exec --provider &lt;p&gt; [--event &lt;e&gt;] [--raw] &lt;script&gt; [args...] [# aw:&lt;id&gt;]'.
/// </summary>
public static class HookFlagParser
{
    /// <summary>Parses CLI arguments and 'AW_SANDBOX' environment state.</summary>
    /// <param name="args">Command-line arguments.</param>
    /// <param name="sandboxEnvValue">Value of 'AW_SANDBOX' from the environment.</param>
    /// <returns>The parsed command, or an 'AW-HOOK-001'/'AW-HOOK-002' error.</returns>
    public static Result<ParsedHookCommand> Parse(IReadOnlyList<string> args, string? sandboxEnvValue)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (args.Count == 0)
        {
            return HooksErrors.InvalidArgs.With("Missing event or subcommand.");
        }

        if (args[0] == "hook-run")
        {
            return ParseWrapper(args);
        }

        var state = new ParseState { Sandbox = string.Equals(sandboxEnvValue, "1", StringComparison.Ordinal) };
        return string.Equals(args[0], "exec", StringComparison.OrdinalIgnoreCase)
            ? ParseExec(args, state)
            : ParseEvent(args, state);
    }

    private static Result<ParsedHookCommand> ParseWrapper(IReadOnlyList<string> args)
    {
        if (args.Count < 3 || !args[1].StartsWith("aw:", StringComparison.Ordinal))
        {
            return HooksErrors.InvalidArgs.With("Expected hook-run aw:<name> <script> [args...]");
        }

        var options = new HookExecutionOptions
        {
            Provider = ProviderKind.Claude,
            RawMode = true,
            CostWrapper = true,
            HookTag = FailOpenCauses.SanitizeToken(args[1][3..], 64, "unknown"),
        };
        return new ParsedHookCommand(IsExec: true, options, args[2], [.. args.Skip(3)]);
    }

    private static Result<ParsedHookCommand> ParseEvent(IReadOnlyList<string> args, ParseState state)
    {
        if (!HookEventKindNames.TryParseCliSlug(args[0], out var eventKind) && !string.Equals(args[0], "dispatch", StringComparison.Ordinal))
        {
            return HooksErrors.UnknownProviderOrEvent.With($"Unknown hook event '{args[0]}'.");
        }

        state.EventKind = string.Equals(args[0], "dispatch", StringComparison.Ordinal) ? null : eventKind;
        var idx = 1;
        while (idx < args.Count)
        {
            var err = ConsumeFlag(args, ref idx, state);
            if (err is not null)
            {
                return err;
            }
        }

        if (state.Provider is not { } provider)
        {
            return HooksErrors.InvalidArgs.With("Missing required --provider <claude|codex|cursor|antigravity>.");
        }

        return new ParsedHookCommand(IsExec: false, state.BuildOptions(provider), ScriptPath: null, []);
    }

    private static Result<ParsedHookCommand> ParseExec(IReadOnlyList<string> args, ParseState state)
    {
        var idx = 1;
        while (idx < args.Count && args[idx].StartsWith("--", StringComparison.Ordinal))
        {
            if (args[idx] == "--")
            {
                idx++;
                break;
            }

            var err = ConsumeFlag(args, ref idx, state);
            if (err is not null)
            {
                return err;
            }
        }

        if (state.Provider is not { } provider)
        {
            return HooksErrors.InvalidArgs.With("Missing required --provider <claude|codex|cursor|antigravity>.");
        }

        if (idx >= args.Count)
        {
            return HooksErrors.InvalidArgs.With("Missing script path for 'aw-hook exec'.");
        }

        var scriptPath = args[idx++];
        var scriptArgs = ExtractScriptArgs(args, idx, state);
        return new ParsedHookCommand(IsExec: true, state.BuildOptions(provider), scriptPath, scriptArgs);
    }

    private static Error? ConsumeFlag(IReadOnlyList<string> args, ref int idx, ParseState state)
    {
        var flag = args[idx];
        switch (flag)
        {
            case "--provider":
                return ReadProvider(args, ref idx, state);
            case "--event":
                return ReadEvent(args, ref idx, state);
            case "--only" when idx + 1 < args.Count:
                state.Only = new HashSet<string>(args[idx + 1].Split(',', StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);
                idx += 2;
                return null;
            case "--exclude":
                return ReadExclude(args, ref idx, state);
            case "--raw":
                state.Raw = true;
                idx++;
                return null;
            case "--sandbox":
                state.Sandbox = true;
                idx++;
                return null;
            default:
                return HooksErrors.InvalidArgs.With($"Unknown flag '{flag}'.");
        }
    }

    private static Error? ReadProvider(IReadOnlyList<string> args, ref int idx, ParseState state)
    {
        if (idx + 1 >= args.Count)
        {
            return HooksErrors.InvalidArgs.With("--provider requires a value.");
        }

        if (!ProviderKindNames.TryParse(args[idx + 1], out var provider))
        {
            return HooksErrors.UnknownProviderOrEvent.With($"Unknown provider '{args[idx + 1]}'.");
        }

        state.Provider = provider;
        idx += 2;
        return null;
    }

    private static Error? ReadEvent(IReadOnlyList<string> args, ref int idx, ParseState state)
    {
        if (idx + 1 >= args.Count)
        {
            return HooksErrors.InvalidArgs.With("--event requires a value.");
        }

        var raw = args[idx + 1];
        state.ExplicitEvent = raw;
        if (HookEventKindNames.TryParseAny(raw, out var kind))
        {
            state.EventKind = kind;
        }

        idx += 2;
        return null;
    }

    private static Error? ReadExclude(IReadOnlyList<string> args, ref int idx, ParseState state)
    {
        if (idx + 1 >= args.Count)
        {
            return HooksErrors.InvalidArgs.With("--exclude requires a comma-separated list.");
        }

        foreach (var item in args[idx + 1].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            _ = state.Excluded.Add(item);
        }

        idx += 2;
        return null;
    }

    private static List<string> ExtractScriptArgs(IReadOnlyList<string> args, int idx, ParseState state)
    {
        var result = new List<string>();
        while (idx < args.Count)
        {
            var token = args[idx];
            if (token == "#")
            {
                if (idx + 1 < args.Count && args[idx + 1].StartsWith("aw:", StringComparison.Ordinal))
                {
                    state.HookTag = args[idx + 1][3..];
                }

                break;
            }

            if (token.StartsWith("#aw:", StringComparison.Ordinal))
            {
                state.HookTag = token[4..];
                break;
            }

            if (token.StartsWith('#'))
            {
                break;
            }

            result.Add(token);
            idx++;
        }

        return result;
    }

    private sealed class ParseState
    {
        public ProviderKind? Provider { get; set; }

        public HookEventKind? EventKind { get; set; }

        public string? ExplicitEvent { get; set; }

        public bool Raw { get; set; }

        public bool Sandbox { get; set; }

        public HashSet<string>? Only { get; set; }

        public string? HookTag { get; set; }

        public HashSet<string> Excluded { get; } = new(StringComparer.OrdinalIgnoreCase);

        public HookExecutionOptions BuildOptions(ProviderKind provider) => new()
        {
            Provider = provider,
            Event = EventKind,
            ExplicitEventName = ExplicitEvent,
            RawMode = Raw,
            SandboxMode = Sandbox,
            ExcludedHandlers = Excluded,
            HookTag = HookTag,
            Only = Only,
        };
    }
}
