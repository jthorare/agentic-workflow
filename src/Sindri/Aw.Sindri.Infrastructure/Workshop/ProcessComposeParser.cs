using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>
/// Parses a native 'process-compose.yaml' (or '.yml') into <see cref="WorkshopStep"/> records.
/// Ported from Clawban, blood/capsules/compose.blood at 5abd7ff898fedcd195e856a6b92bd5ffcd26a1a0. See NOTICE.md.
/// </summary>
internal static class ProcessComposeParser
{
    internal const string PageProcess = "web";
    internal const string AppProcess = "app";

    private static readonly string[] _rootKeys =
        ["version", "name", "is_strict", "environment", "processes", "log_level", "log_location", "log_length", "log_configuration"];

    /// <summary>Repo-root compose filenames checked in discovery order before <see cref="WorkshopPlan.RelativePath"/>.</summary>
    internal static IReadOnlyList<string> FileNames { get; } = ["process-compose.yaml", "process-compose.yml"];

    /// <summary>Parses a compose file. Returns success with null when the file defines neither 'web' nor a native 'app'.</summary>
    internal static Result<IReadOnlyList<WorkshopStep>?> Parse(string text)
    {
        var (root, parseErr) = StrictYamlReader.Parse(text);
        if (parseErr is not null)
        {
            return LooksLikeWorkshop(text)
                ? SindriErrors.WorkshopFileInvalid.With(string.Create(CultureInfo.InvariantCulture, $"line {parseErr.Line}: {parseErr.Message}"))
                : Results.Success<IReadOnlyList<WorkshopStep>?>(value: null);
        }

        if (root is not { Kind: StrictYamlKind.Map } || root.Field("processes") is not { Kind: StrictYamlKind.Map } processes)
        {
            return Results.Success<IReadOnlyList<WorkshopStep>?>(value: null);
        }

        return HasWorkshopProcess(processes.Fields)
            ? ParseSteps(root, processes.Fields)
            : Results.Success<IReadOnlyList<WorkshopStep>?>(value: null);
    }

    internal static Error? OnlyKeys(StrictYamlNode map, string who, IReadOnlyList<string> allowed)
    {
        if (map.Kind != StrictYamlKind.Map)
        {
            return SindriErrors.WorkshopFileInvalid.With($"{who} isn't a map.");
        }

        foreach (var field in map.Fields)
        {
            if (!allowed.Contains(field.Key, StringComparer.Ordinal))
            {
                return SindriErrors.WorkshopFileInvalid.With($"{who} has '{field.Key}', which Workshop doesn't follow.");
            }
        }

        return null;
    }

    internal static Result<string> TextOf(StrictYamlNode map, string key, string who) => map.Field(key) switch
    {
        null => string.Empty,
        { Kind: StrictYamlKind.Scalar } scalar => scalar.Text,
        _ => SindriErrors.WorkshopFileInvalid.With($"{who} has a '{key}' that isn't text."),
    };

    internal static Result<string> Plain(StrictYamlNode map, string key, string who)
    {
        var text = TextOf(map, key, who);
        if (text.IsError)
        {
            return text.Error;
        }

        return text.Value.Contains('$', StringComparison.Ordinal)
            ? SindriErrors.WorkshopFileInvalid.With($"{who} has a variable in '{key}', which Workshop doesn't fill in.")
            : text.Value;
    }

    internal static Result<IReadOnlyDictionary<string, string>> ReadEnv(StrictYamlNode map, string who)
    {
        var env = new Dictionary<string, string>(StringComparer.Ordinal);
        if (map.Field("environment") is not { } found)
        {
            return env;
        }

        if (found.Kind != StrictYamlKind.List)
        {
            return SindriErrors.WorkshopFileInvalid.With($"{who} needs its environment as a list of NAME=value.");
        }

        foreach (var item in found.Items)
        {
            if (AddEnvItem(item, who, env) is { } err)
            {
                return err;
            }
        }

        return env;
    }

    private static Result<IReadOnlyList<WorkshopStep>?> ParseSteps(StrictYamlNode root, IReadOnlyList<KeyValuePair<string, StrictYamlNode>> processes)
    {
        if (OnlyKeys(root, "The file", _rootKeys) is { } rootErr)
        {
            return rootErr;
        }

        var shared = ReadEnv(root, "The file");
        if (shared.IsError)
        {
            return shared.Error;
        }

        var steps = new List<WorkshopStep>(processes.Count);
        foreach (var entry in processes)
        {
            var step = ProcessComposeStep.Read(entry, processes, shared.Value);
            if (step.IsError)
            {
                return step.Error;
            }

            steps.Add(step.Value);
        }

        return Results.Success<IReadOnlyList<WorkshopStep>?>(steps);
    }

    private static Error? AddEnvItem(StrictYamlNode item, string who, Dictionary<string, string> env)
    {
        if (item.Kind != StrictYamlKind.Scalar)
        {
            return SindriErrors.WorkshopFileInvalid.With($"{who} has something in its environment that isn't NAME=value.");
        }

        var eq = item.Text.IndexOf('=', StringComparison.Ordinal);
        if (eq <= 0)
        {
            return SindriErrors.WorkshopFileInvalid.With($"{who} has '{item.Text}' in its environment, which isn't NAME=value.");
        }

        var key = item.Text[..eq];
        if (!IsEnvKey(key))
        {
            return SindriErrors.WorkshopFileInvalid.With($"{who} has '{key}' in its environment, which isn't a valid variable name.");
        }

        if (!WorkshopEnvironment.MaySetStepEnv(key))
        {
            return SindriErrors.WorkshopFileInvalid.With($"{who} sets {key} in its environment, which Workshop refuses.");
        }

        var val = ProcessComposePorts.WithPorts(item.Text[(eq + 1)..], who);
        if (val.IsError)
        {
            return val.Error;
        }

        if (!string.Equals(val.Value, "${" + key + "}", StringComparison.Ordinal))
        {
            env[key] = val.Value;
        }

        return null;
    }

    private static bool IsEnvKey(string key) =>
        key.Length is > 0 and <= 200
        && (char.IsAsciiLetter(key[0]) || key[0] == '_')
        && key.All(static c => char.IsAsciiLetterOrDigit(c) || c == '_');

    private static bool LooksLikeWorkshop(string text)
    {
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        var hasWeb = lines.Any(static l => HasProcessKey(l, PageProcess));
        var hasApp = lines.Any(static l => HasProcessKey(l, AppProcess)) && text.Contains("exit_on_end", StringComparison.Ordinal);
        return hasWeb || hasApp;
    }

    private static bool HasProcessKey(string line, string name)
    {
        var trimmed = line.TrimStart();
        return trimmed.StartsWith(name, StringComparison.Ordinal) && trimmed[name.Length..].TrimStart().StartsWith(':');
    }

    private static bool HasWorkshopProcess(IReadOnlyList<KeyValuePair<string, StrictYamlNode>> processes) =>
        processes.Any(static p => string.Equals(p.Key, PageProcess, StringComparison.Ordinal) || (string.Equals(p.Key, AppProcess, StringComparison.Ordinal) && ProcessComposeStep.ClaimsExitOnEnd(p.Value)));
}
