using System.Collections.Frozen;
using Aw.Kernel;
using Aw.Sindri.Core;

namespace Aw.Sindri.Host.Sandbox;

/// <summary>
/// Strict read-only allowlist for the host-side `gh` proxy used by non-push sandbox Steps.
/// Every command outside the allowlist is refused before resolving credentials or spawning `gh`.
/// </summary>
internal static class SandboxGhReadPolicy
{
    private static readonly FrozenSet<string> _globalReadFlags = FrozenSet.Create(StringComparer.Ordinal, "--help", "-h", "--version");

    private static readonly FrozenDictionary<string, FrozenSet<string>> _allowedSubcommands = new Dictionary<string, FrozenSet<string>>(StringComparer.Ordinal)
    {
        ["issue"] = FrozenSet.Create(StringComparer.Ordinal, "view", "list", "status"),
        ["pr"] = FrozenSet.Create(StringComparer.Ordinal, "view", "list", "diff", "checks", "status"),
        ["repo"] = FrozenSet.Create(StringComparer.Ordinal, "view", "list"),
        ["run"] = FrozenSet.Create(StringComparer.Ordinal, "view", "list"),
        ["workflow"] = FrozenSet.Create(StringComparer.Ordinal, "view", "list"),
        ["release"] = FrozenSet.Create(StringComparer.Ordinal, "view", "list"),
        ["label"] = FrozenSet.Create(StringComparer.Ordinal, "list"),
        ["search"] = FrozenSet.Create(StringComparer.Ordinal, "issues", "prs", "repos", "code", "commits"),
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private static readonly FrozenSet<string> _apiWriteFlags = FrozenSet.Create(StringComparer.Ordinal, "-f", "-F", "--field", "--raw-field", "--input");

    internal static Result<Unit> Check(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (args.Count == 0 || _globalReadFlags.Contains(args[0]) || string.Equals(args[0], "help", StringComparison.Ordinal))
        {
            return Unit.Value;
        }

        if (HasForbiddenGlobalFlag(args) is { } forbidden)
        {
            return forbidden;
        }

        var command = args[0];
        if (string.Equals(command, "api", StringComparison.Ordinal))
        {
            return CheckApi(args);
        }

        return CheckSubcommand(command, args);
    }

    private static Error? HasForbiddenGlobalFlag(IReadOnlyList<string> args) =>
        args.Any(static a => string.Equals(a, "--web", StringComparison.Ordinal) || string.Equals(a, "-w", StringComparison.Ordinal))
            ? SindriErrors.AuthRefused.With("gh: '--web' / '-w' is not allowed in a read-only sandbox Step")
            : null;

    private static Result<Unit> CheckSubcommand(string command, IReadOnlyList<string> args)
    {
        if (!_allowedSubcommands.TryGetValue(command, out var subcommands))
        {
            return SindriErrors.AuthRefused.With($"gh: '{command}' is not allowed in a read-only sandbox Step (only read-only issue/pr/repo/run/workflow/release/label/search/api GET commands are permitted)");
        }

        if (args.Count < 2 || _globalReadFlags.Contains(args[1]))
        {
            return Unit.Value;
        }

        return subcommands.Contains(args[1])
            ? Unit.Value
            : SindriErrors.AuthRefused.With($"gh: '{command} {args[1]}' is not allowed in a read-only sandbox Step");
    }

    private static Result<Unit> CheckApi(IReadOnlyList<string> args)
    {
        for (var i = 1; i < args.Count; i++)
        {
            if (CheckApiArg(args, ref i) is { } error)
            {
                return error;
            }
        }

        return Unit.Value;
    }

    private static Error? CheckApiArg(IReadOnlyList<string> args, ref int index)
    {
        var arg = args[index];
        if (IsWriteApiFlag(arg))
        {
            return SindriErrors.AuthRefused.With($"gh api: '{arg}' implies a write request and is not allowed in a read-only sandbox Step");
        }

        if (TryFlagValue(args, ref index, "-X", "--method", out var method))
        {
            return string.Equals(method, "GET", StringComparison.OrdinalIgnoreCase)
                ? null
                : SindriErrors.AuthRefused.With($"gh api: HTTP method '{method}' is not allowed in a read-only sandbox Step (only GET is permitted)");
        }

        if (TryFlagValue(args, ref index, "--hostname", "--hostname", out var host))
        {
            return string.Equals(host, "github.com", StringComparison.OrdinalIgnoreCase)
                ? null
                : SindriErrors.AuthRefused.With($"gh api: hostname '{host}' is not allowed in a read-only sandbox Step (only github.com is permitted)");
        }

        return IsGraphqlEndpoint(arg)
            ? SindriErrors.AuthRefused.With("gh api: GraphQL endpoints are not allowed in a read-only sandbox Step (use REST GET endpoints or read-only gh subcommands)")
            : null;
    }

    private static bool IsWriteApiFlag(string arg) =>
        _apiWriteFlags.Contains(arg)
        || arg.StartsWith("--field=", StringComparison.Ordinal)
        || arg.StartsWith("--raw-field=", StringComparison.Ordinal)
        || arg.StartsWith("--input=", StringComparison.Ordinal)
        || arg.StartsWith("-f", StringComparison.Ordinal)
        || arg.StartsWith("-F", StringComparison.Ordinal);

    private static bool TryFlagValue(IReadOnlyList<string> args, ref int index, string shortName, string longName, out string value)
    {
        var arg = args[index];
        if (string.Equals(arg, shortName, StringComparison.Ordinal) || string.Equals(arg, longName, StringComparison.Ordinal))
        {
            value = index + 1 < args.Count ? args[++index] : string.Empty;
            return true;
        }

        if (shortName.Length == 2 && arg.StartsWith(shortName, StringComparison.Ordinal))
        {
            value = arg[2..];
            return true;
        }

        var prefix = longName + "=";
        if (arg.StartsWith(prefix, StringComparison.Ordinal))
        {
            value = arg[prefix.Length..];
            return true;
        }

        value = string.Empty;
        return false;
    }

    private static bool IsGraphqlEndpoint(string arg)
    {
        if (arg.StartsWith('-'))
        {
            return false;
        }

        var trimmed = arg.Trim().TrimStart('/');
        return string.Equals(trimmed, "graphql", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("graphql?", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("graphql/", StringComparison.OrdinalIgnoreCase);
    }
}
