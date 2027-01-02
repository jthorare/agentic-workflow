using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Hooks.Core.Model;

namespace Aw.Hooks.Features.Protocol.Pipeline;

/// <summary>heavy-nudge (#7482): advises 'heavy' in front of a raw build, test or simulator command, and a lower '-m'. It never blocks.</summary>
internal sealed partial class HookCall
{
    private static readonly string[] _heavyTools = ["dotnet", "xcodebuild", "simctl", "ios-sim", "playwright", "ui-evidence", "Aw.Evidence"];

    internal HookDecision Heavy()
    {
        if (Env("AW_HEAVY_NUDGE_DISABLE") == "1" || Env("AW_HEAVY_LOCK_HELD") == "1"
            || !_heavyTools.Any(tool => Command.Contains(tool, StringComparison.Ordinal)))
        {
            return Allow;
        }

        return HeavyNote(Command, depth: 0) is { } note ? Note("heavy-nudge: " + note) : Allow;
    }

    private string? HeavyNote(string text, int depth)
    {
        foreach (var (raw, _) in ShellWords.Commands(text))
        {
            var words = HeavyCommands.ShellScript(ShellWords.Unwrap(raw), out var inline);
            var note = inline is not null && depth < 2 ? HeavyNote(inline, depth + 1) : words.Length == 0 ? null : HeavyAdvice(words);
            if (note is not null)
            {
                return note;
            }
        }

        return null;
    }

    private string? HeavyAdvice(string[] words)
    {
        if (HeavyCommands.Wrapped(words) is { } wrapped)
        {
            return MaxCpuAdvice(wrapped);
        }

        if (!HeavyCommands.Starts(words))
        {
            return null;
        }

        var type = HeavyCommands.Classify(words);
        return type switch
        {
            HeavyCommands.SharedPool => SharedPoolAdvice(words),
            "dotnet-build" => "run this under `heavy <cmd>` (or `heavy --type dotnet-build <cmd>`) instead of "
                + $"invoking dotnet directly (applies the slot cap, {CapFlag()}, and MSBUILDDISABLENODEREUSE=1).",
            "dotnet-test" => "run this under `heavy <cmd>` (or `heavy --type dotnet-test <cmd>`) instead of "
                + "invoking dotnet test directly (applies the dotnet-test slot cap and CPU/timeout limits).",
            "xcodebuild" or "ios-sim" => $"run this under `heavy --type {type} <cmd>` (or `heavy <cmd>`) instead of invoking {type} directly "
                + $"(applies {type} lock isolation).",
            "playwright" or "ui-evidence" => $"run this under `heavy --type {type} <cmd>` (or `heavy <cmd>`) instead of invoking {type} directly "
                + $"(applies the {type} concurrency cap).",
            _ => null,
        };
    }

    // A whole-solution command stays on the box-wide pool that checks memory, so the advice never names a '--type' for it.
    private string? SharedPoolAdvice(string[] words) =>
        HeavyCommands.Name(words[0]) != "dotnet" ? null : words[1] switch
        {
            "build" or "msbuild" or "publish" or "pack" or "restore" =>
                "run this under `heavy <cmd>` instead of invoking dotnet directly "
                + $"(applies the box-wide memory-guarded lock, {CapFlag()}, and MSBUILDDISABLENODEREUSE=1).",
            "test" => "run this under `heavy <cmd>` instead of invoking dotnet test directly (applies the heavy lock, CPU, and timeout limits).",
            "format" => "run this under `heavy <cmd>` instead of invoking dotnet format directly (applies the box-wide memory-guarded lock and CPU limits).",
            _ => null,
        };

    private string? MaxCpuAdvice(string[] words)
    {
        if (HeavyCommands.MaxCpu(words) is not var (text, value) || MaxCpuCap() is not (> 0 and var cap))
        {
            return null;
        }

        var shown = text.Length <= 64 ? text : text[..64] + "...";
        if (value is null)
        {
            return string.Create(CultureInfo.InvariantCulture, $"bare {shown} uses unbounded MSBuild parallelism (cap is -m:{cap}). "
                + $"Omit bare -m so heavy injects -m:{cap}.");
        }

        return value > cap
            ? string.Create(CultureInfo.InvariantCulture, $"{shown} exceeds the dotnet-build MSBuild cap (-m:{cap}). "
                + $"Prefer `heavy ...` without overriding -m above {cap} to avoid CPU load spikes.")
            : null;
    }

    private string CapFlag() => "-m:" + MaxCpuCap().ToString(CultureInfo.InvariantCulture);

    private int MaxCpuCap() => HeavyCommands.Number(Env("AW_HEAVY_MSBUILD_M")) ?? RegistryMaxCpu() ?? 2;

    private int? RegistryMaxCpu()
    {
        var classes = Parse(Files.Read(Env("AW_HEAVY_REGISTRY", State + "/heavy-registry.json")))?["classes"] as JsonObject;
        return HeavyCommands.Number(Field(classes?["dotnet-build"], "msbuild_m"));
    }
}
