using System.Globalization;
using System.Text.RegularExpressions;

namespace Aw.Hooks.Features.Protocol.Pipeline;

/// <summary>
/// Names the 'heavy' job type of one shell command. The same order as 'heavy_classify_cmd' and 'heavy_scan_msbuild_m' in
/// 'config/lib/heavy-config.sh', which scripts/heavy.sh routes with; HeavyNudgeTests runs both on the same commands.
/// </summary>
internal static partial class HeavyCommands
{
    internal const string SharedPool = "default";

    private static readonly string[] _projects = [".csproj ", ".fsproj ", ".vbproj ", ".proj ", " --project ", " --project="];
    private static readonly string[] _helpFlags = ["-h", "-help", "--help", "-?", "-version", "--version", "-ver", "-showsdks"];

    internal static string Classify(string[] words)
    {
        var line = " " + string.Join(' ', words) + " ";
        line = line.Replace("/dotnet ", " dotnet ", StringComparison.Ordinal).Replace("/xcodebuild ", " xcodebuild ", StringComparison.Ordinal);
        if (Any(line, "bash-tests.sh", ".test.sh"))
        {
            return "bash-test";
        }

        if (Any(line, ".sln ", ".slnx ", " --solution ", " --solution="))
        {
            return SharedPool;
        }

        return Dotnet(line) ?? Tool(line);
    }

    private static string? Dotnet(string line)
    {
        if (Any(line, " dotnet test "))
        {
            return !Any(line, " --no-build ") && Any(line, [.. _projects, " tests/"]) ? "dotnet-test" : SharedPool;
        }

        if (Any(line, " dotnet build ", " dotnet msbuild ", " dotnet restore "))
        {
            return Any(line, _projects) ? "dotnet-build" : SharedPool;
        }

        if (Any(line, " dotnet publish ", " dotnet pack ", " dotnet format "))
        {
            return SharedPool;
        }

        if (!Any(line, " dotnet run "))
        {
            return null;
        }

        return Any(line, "Aw.Evidence", "ui-evidence") ? "ui-evidence" : "dotnet-build";
    }

    private static string Tool(string line) =>
        Any(line, " xcodebuild ") ? "xcodebuild"
        : Any(line, "ios-sim", " simctl ") ? "ios-sim"
        : Any(line, "ui-evidence", "Aw.Evidence") ? "ui-evidence"
        : Any(line, "playwright") ? "playwright"
        : SharedPool;

    private static bool Any(string line, params ReadOnlySpan<string> parts)
    {
        foreach (var part in parts)
        {
            if (line.Contains(part, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The command without the shell words in front of it, or the script a shell runs; null for a 'sh -c' payload in <paramref name="inline"/>.</summary>
    internal static string[] ShellScript(string[] words, out string? inline)
    {
        inline = null;
        if (!IsShell(words))
        {
            return words;
        }

        var i = 1;
        while (i < words.Length && IsShellFlag(words[i]))
        {
            var flag = words[i++];
            if (ShortFlag(flag, 'o'))
            {
                i++;   // -o and +o take the option's name
            }

            if (flag[0] == '-' && ShortFlag(flag, 'c'))
            {
                inline = words.ElementAtOrDefault(i) ?? "";
                return [];
            }
        }

        var rest = words[i..];
        rest = rest is ["--", ..] ? rest[1..] : rest;
        return rest.Length > 0 ? [words[0], .. rest] : [];
    }

    private static bool IsShell(string[] words) => words.Length > 0 && Tokens.OneOf(Name(words[0]), "bash", "sh", "zsh");

    private static bool IsShellFlag(string word) => word.Length > 1 && word[0] is '-' or '+' && word != "--";

    private static bool ShortFlag(string flag, char letter) => flag.AsSpan(1).IndexOf(letter) >= 0 && flag.Skip(1).All(char.IsAsciiLetter);

    /// <summary>True when the command starts one of the tools 'heavy' has a pool for, and does work (no help, version or listing).</summary>
    internal static bool Starts(string[] words)
    {
        var second = words.Length > 1 ? words[1] : "";
        return Name(words[0]) switch
        {
            "dotnet" => !Tokens.OneOf(second, "", "--info", "--list-sdks", "--list-runtimes", "clean", "sln", "new") && !Help(words),
            "xcodebuild" => !Help(words),
            "ui-evidence" => !Tokens.OneOf(second, "", "doctor") && !Help(words[..2]),
            "xcrun" or "playwright" or "ios-sim" or "ios-sim.sh" => true,
            "npx" => NpxPackage(words) is { } package && Any(package, "playwright", "ui-evidence"),
            "bash" or "sh" or "zsh" => second.EndsWith("ios-sim.sh", StringComparison.Ordinal) || second.Contains("ui-evidence", StringComparison.Ordinal),
            _ => false,
        };
    }

    private static bool Help(string[] words) => words.Skip(1).TakeWhile(static w => w != "--").Any(static w => _helpFlags.Contains(w, StringComparer.Ordinal));

    private static string? NpxPackage(string[] words)
    {
        for (var i = 1; i < words.Length; i++)
        {
            if (Tokens.OneOf(words[i], "-p", "--package"))
            {
                i++;
            }
            else if (!words[i].StartsWith('-'))
            {
                return words[i];
            }
        }

        return null;
    }

    /// <summary>The arguments of 'heavy' or 'heavy.sh' after its own flags, or null when the command isn't wrapped.</summary>
    internal static string[]? Wrapped(string[] words)
    {
        var shell = words.Length > 1 && IsShell(words);
        var i = shell ? 1 : 0;
        if (!Tokens.OneOf(Name(words[i]), "heavy", "heavy.sh"))
        {
            return null;
        }

        for (i++; i < words.Length; i++)
        {
            if (words[i] == "--type")
            {
                i++;
            }
            else if (!Tokens.OneOf(words[i], "--light", "--expensive") && !words[i].StartsWith("--type=", StringComparison.Ordinal))
            {
                break;
            }
        }

        return i < words.Length ? words[i..] : [];
    }

    /// <summary>The last MSBuild '-m' flag of a dotnet build command: its text and its number (null for a bare '-m'). Null when there is none.</summary>
    internal static (string Text, int? Value)? MaxCpu(string[] words)
    {
        if (words.Length < 2 || !TakesMaxCpu(words))
        {
            return null;
        }

        (string, int?)? found = null;
        for (var i = 2; i < words.Length && words[i] != "--"; i++)
        {
            var match = MaxCpuFlag.Match(words[i]);
            if (!match.Success)
            {
                continue;
            }

            var next = !match.Groups["sep"].Success && i + 1 < words.Length ? Number(words[i + 1]) : null;
            found = next is null ? (words[i], Number(match.Groups["value"].Value)) : (words[i] + " " + words[++i], next);
        }

        return found;
    }

    private static bool TakesMaxCpu(string[] words) =>
        Name(words[0]) == "dotnet" && Tokens.OneOf(words[1], "build", "msbuild", "publish", "pack", "restore") && !Help(words);

    internal static int? Number(string text) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : null;

    internal static string Name(string path) => path[(path.LastIndexOf('/') + 1)..];

    [GeneratedRegex("^(?:-m|/m|--?maxcpucount|/maxcpucount)(?:(?<sep>[:=])(?<value>.*))?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 200)]
    private static partial Regex MaxCpuFlag { get; }
}
