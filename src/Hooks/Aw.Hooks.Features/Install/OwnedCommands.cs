using System.Text.RegularExpressions;

namespace Aw.Hooks.Features.Install;

/// <summary>Tells the toolkit's own hook commands from a person's, in the form this installer writes and in every form the bash installers wrote.</summary>
internal static partial class OwnedCommands
{
    // Bash entries whose tag isn't their handler's name.
    private static readonly Dictionary<string, string> _renamed = new(StringComparer.Ordinal)
    {
        ["fleet"] = "fleet-state",
        ["probe"] = HookPacks.ProbeHandler,
        ["trait-check-edit"] = "trait-check",
        ["trait-check-stop"] = "trait-check",
    };

    private static readonly string[] _named = [HookEntry.NativeId, HookEntry.ProbeId];

    // Hooks the toolkit no longer has: their entries go and nothing takes their place.
    private static readonly string[] _retired = ["prism-context", "bridge-context"];

    /// <summary>The handlers an entry of ours runs (none for a retired hook), or null when the command isn't ours.</summary>
    internal static IReadOnlyList<string>? Handlers(string command)
    {
        if (Native.Match(command) is { Success: true } native)
        {
            return [.. native.Groups["ids"].Value.Split(',', StringSplitOptions.RemoveEmptyEntries)];
        }

        if (PrismRoute.IsMatch(command))
        {
            return [];
        }

        var tag = Tag.Match(command);
        var script = Script.Match(command);
        var name = tag.Success ? tag.Groups["id"].Value : script.Success ? script.Groups["name"].Value : null;
        return name is null ? null : Known(name);
    }

    /// <summary>The handlers of one of Antigravity's named hooks ('aw:&lt;id&gt;'), or null when the name isn't ours.</summary>
    internal static IReadOnlyList<string>? Named(string name) =>
        _named.Contains(name, StringComparer.Ordinal) ? [] : name.StartsWith("aw:", StringComparison.Ordinal) ? Known(name[3..]) : null;

    private static List<string>? Known(string name)
    {
        var handler = _renamed.GetValueOrDefault(name, name);
        return _retired.Contains(handler, StringComparer.Ordinal) ? []
            : HookPacks.Rows.Any(r => r.Handler == handler) ? [handler]
            : null;
    }

    [GeneratedRegex("aw-hook[\"']? .*--only (?<ids>[a-z0-9,-]+) # aw:(native|probe)$",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 500)]
    private static partial Regex Native { get; }

    [GeneratedRegex("# aw:(?<id>[a-z0-9-]+)$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 500)]
    private static partial Regex Tag { get; }

    // The base entries had no tag: the whole command was one script path, '~/.claude/hooks/<name>.sh' or '<separate home>/hooks/<name>.sh'.
    [GeneratedRegex("^[\"']?(~|\\$HOME|/)[^;|&<>]*/hooks/(?<name>[a-z0-9-]+)\\.sh[\"']?$",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 500)]
    private static partial Regex Script { get; }

    [GeneratedRegex("/hooks/prism-route/on_prompt\\.py([\\s'\"]|$)",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 500)]
    private static partial Regex PrismRoute { get; }
}
