using Aw.Kernel;
using Aw.Workshop.Core;

namespace Aw.Workshop.Infrastructure;

/// <summary>Parses and validates one process entry inside 'process-compose.yaml'.</summary>
internal static class ProcessComposeStep
{
    private static readonly string[] _processKeys =
        ["command", "description", "working_dir", "environment", "env_file", "is_dotenv_disabled", "depends_on", "readiness_probe", "availability", "shutdown", "namespace", "log_location", "log_configuration"];

    private static readonly string[] _availabilityKeys = ["restart", "exit_on_end"];
    private static readonly string[] _dependsOnKeys = ["condition"];
    private static readonly HashSet<string> _allowedRestarts = new(StringComparer.Ordinal) { string.Empty, "no", "exit_on_failure" };
    private static readonly HashSet<string> _allowedBooleans = new(StringComparer.Ordinal) { string.Empty, "false", "true" };

    /// <summary>Whether <paramref name="process"/> sets 'availability.exit_on_end' to anything other than empty or false.</summary>
    internal static bool ClaimsExitOnEnd(StrictYamlNode process) =>
        process.Field("availability")?.Field("exit_on_end") is { } v
        && !(v.Kind == StrictYamlKind.Scalar && (v.Text.Length == 0 || string.Equals(v.Text, "false", StringComparison.Ordinal)));

    /// <summary>Reads one process entry into a <see cref="WorkshopStep"/>.</summary>
    internal static Result<WorkshopStep> Read(KeyValuePair<string, StrictYamlNode> entry, IReadOnlyList<KeyValuePair<string, StrictYamlNode>> processes, IReadOnlyDictionary<string, string> shared)
    {
        var (name, node) = (entry.Key, entry.Value);
        var who = $"Process '{name}'";
        if (ProcessComposeParser.OnlyKeys(node, who, _processKeys) is { } keyErr)
        {
            return keyErr;
        }

        var command = ReadCommand(node, who);
        if (command.IsError)
        {
            return command.Error;
        }

        if (ValidateRole(name, node, IsServer(node), IsApp(entry), processes) is { } roleErr)
        {
            return roleErr;
        }

        return Build(entry, command.Value, processes, shared);
    }

    private static Result<WorkshopStep> Build(KeyValuePair<string, StrictYamlNode> entry, string command, IReadOnlyList<KeyValuePair<string, StrictYamlNode>> processes, IReadOnlyDictionary<string, string> shared)
    {
        var (name, node) = (entry.Key, entry.Value);
        var who = $"Process '{name}'";
        var paths = ReadPaths(node, who);
        if (paths.IsError)
        {
            return paths.Error;
        }

        var portVar = WorkshopStep.PortVariable(name);
        var env = MergeEnv(node, shared, who, IsServer(node), portVar);
        if (env.IsError)
        {
            return env.Error;
        }

        var deps = ReadDependsOn(node, processes, who);
        if (deps.IsError)
        {
            return deps.Error;
        }

        var probe = ReadOptionalProbe(node, who, portVar);
        if (probe.IsError)
        {
            return probe.Error;
        }

        var kind = IsApp(entry) ? WorkshopStepKind.App : IsServer(node) ? WorkshopStepKind.Server : WorkshopStepKind.Command;
        var open = string.Equals(name, ProcessComposeParser.PageProcess, StringComparison.Ordinal);
        return new WorkshopStep(name, kind, ["/bin/bash", "-c", command], paths.Value.Dir, probe.Value.Ready, paths.Value.EnvFile, open, env.Value, deps.Value, probe.Value.Timeout);
    }

    private static Result<(string? Ready, TimeSpan? Timeout)> ReadOptionalProbe(StrictYamlNode node, string who, string portVar)
    {
        if (node.Field("readiness_probe") is not { } probe)
        {
            return (null, null);
        }

        var parsed = ProcessComposeProbe.Read(probe, who, portVar);
        if (parsed.IsError)
        {
            return parsed.Error;
        }

        return (parsed.Value.ReadyPath, parsed.Value.ReadyTimeout);
    }

    private static Result<string> ReadCommand(StrictYamlNode node, string who)
    {
        var raw = ProcessComposeParser.TextOf(node, "command", who);
        if (raw.IsError)
        {
            return raw.Error;
        }

        var command = ProcessComposePorts.WithPorts(raw.Value.Trim(), who);
        if (command.IsError)
        {
            return command.Error;
        }

        return command.Value.Length == 0 ? WorkshopErrors.WorkshopFileInvalid.With($"{who} has no command.") : command.Value;
    }

    private static Error? ValidateRole(string name, StrictYamlNode node, bool hasProbe, bool isApp, IReadOnlyList<KeyValuePair<string, StrictYamlNode>> processes)
    {
        var who = $"Process '{name}'";
        if (node.Field("availability") is { } availability && ValidateAvailability(availability, who, isApp) is { } availErr)
        {
            return availErr;
        }

        if (!hasProbe && string.Equals(name, ProcessComposeParser.PageProcess, StringComparison.Ordinal))
        {
            return WorkshopErrors.WorkshopFileInvalid.With($"{who} is the page Workshop opens, so it needs a readiness_probe with http_get.");
        }

        return !hasProbe && !isApp && !processes.Any(o => WaitsForCompletion(o.Value, name))
            ? WorkshopErrors.WorkshopFileInvalid.With($"{who} has no readiness_probe, and no process waits for it with process_completed_successfully.")
            : null;
    }

    private static Error? ValidateAvailability(StrictYamlNode availability, string who, bool isApp) =>
        ProcessComposeParser.OnlyKeys(availability, who + ", availability,", _availabilityKeys)
        ?? ValidateRestart(availability, who)
        ?? ValidateExitOnEnd(availability, who, isApp);

    private static Error? ValidateRestart(StrictYamlNode availability, string who)
    {
        var restart = ProcessComposeParser.TextOf(availability, "restart", who);
        if (restart.IsError)
        {
            return restart.Error;
        }

        return _allowedRestarts.Contains(restart.Value)
            ? null
            : WorkshopErrors.WorkshopFileInvalid.With($"{who} has restart: {restart.Value}, but Workshop never restarts a process.");
    }

    private static Error? ValidateExitOnEnd(StrictYamlNode availability, string who, bool isApp)
    {
        var exitOnEnd = ProcessComposeParser.TextOf(availability, "exit_on_end", who);
        if (exitOnEnd.IsError)
        {
            return exitOnEnd.Error;
        }

        if (!_allowedBooleans.Contains(exitOnEnd.Value))
        {
            return WorkshopErrors.WorkshopFileInvalid.With($"{who} has exit_on_end: {exitOnEnd.Value}, which isn't true or false.");
        }

        return string.Equals(exitOnEnd.Value, "true", StringComparison.Ordinal) && !isApp
            ? WorkshopErrors.WorkshopFileInvalid.With(
                $"{who} has exit_on_end: true, which is only supported on native app process '{ProcessComposeParser.AppProcess}'.")
            : null;
    }

    private static Result<(string? Dir, string? EnvFile)> ReadPaths(StrictYamlNode node, string who)
    {
        var rawDir = ProcessComposeParser.Plain(node, "working_dir", who);
        if (rawDir.IsError)
        {
            return rawDir.Error;
        }

        var dir = ProcessComposePorts.NormalizeRelativePath(workingDir: null, rawDir.Value, who, "working_dir", allowRoot: true);
        if (dir.IsError)
        {
            return dir.Error;
        }

        var rawEnv = ProcessComposeParser.Plain(node, "env_file", who);
        if (rawEnv.IsError)
        {
            return rawEnv.Error;
        }

        var envFile = ProcessComposePorts.NormalizeRelativePath(dir.Value, rawEnv.Value, who, "env_file", allowRoot: false);
        return envFile.IsError ? envFile.Error : (dir.Value, envFile.Value);
    }

    private static Result<IReadOnlyDictionary<string, string>?> MergeEnv(StrictYamlNode node, IReadOnlyDictionary<string, string> shared, string who, bool hasProbe, string portVar)
    {
        var own = ProcessComposeParser.ReadEnv(node, who);
        if (own.IsError)
        {
            return own.Error;
        }

        var merged = new Dictionary<string, string>(shared, StringComparer.Ordinal);
        var selfPort = "${" + portVar + "}";
        foreach (var (key, value) in own.Value)
        {
            if (hasProbe && string.Equals(key, "PORT", StringComparison.Ordinal) && string.Equals(value, selfPort, StringComparison.Ordinal))
            {
                _ = merged.Remove(key);
                continue;
            }

            merged[key] = value;
        }

        return merged.Count == 0 ? Results.Success<IReadOnlyDictionary<string, string>?>(value: null) : merged;
    }

    private static Result<IReadOnlyList<string>?> ReadDependsOn(StrictYamlNode node, IReadOnlyList<KeyValuePair<string, StrictYamlNode>> processes, string who)
    {
        if (node.Field("depends_on") is not { } on)
        {
            return Results.Success<IReadOnlyList<string>?>(value: null);
        }

        if (on.Kind != StrictYamlKind.Map)
        {
            return WorkshopErrors.WorkshopFileInvalid.With($"{who} needs a condition for each process in depends_on.");
        }

        var deps = new List<string>(on.Fields.Count);
        foreach (var entry in on.Fields)
        {
            if (ValidateDependency(entry, processes, who) is { } err)
            {
                return err;
            }

            deps.Add(entry.Key);
        }

        return deps.Count == 0 ? Results.Success<IReadOnlyList<string>?>(value: null) : deps;
    }

    private static Error? ValidateDependency(KeyValuePair<string, StrictYamlNode> entry, IReadOnlyList<KeyValuePair<string, StrictYamlNode>> processes, string who)
    {
        var found = processes.Where(p => string.Equals(p.Key, entry.Key, StringComparison.Ordinal)).ToList();
        if (found.Count == 0)
        {
            return WorkshopErrors.WorkshopFileInvalid.With($"{who} depends on '{entry.Key}', which isn't in the file.");
        }

        var other = found[0];
        if (ProcessComposeParser.OnlyKeys(entry.Value, $"{who}, depends_on '{entry.Key}',", _dependsOnKeys) is { } keyErr)
        {
            return keyErr;
        }

        if (IsApp(other) && !IsServer(other.Value))
        {
            return WorkshopErrors.WorkshopFileInvalid.With($"{who} can't depend on native app '{entry.Key}', which has no readiness_probe.");
        }

        var wanted = IsServer(other.Value) ? "process_healthy" : "process_completed_successfully";
        var cond = ProcessComposeParser.TextOf(entry.Value, "condition", who);
        return cond.IsError
            ? cond.Error
            : string.Equals(cond.Value, wanted, StringComparison.Ordinal)
                ? null
                : WorkshopErrors.WorkshopFileInvalid.With($"{who} has to wait for '{entry.Key}' with condition: {wanted}.");
    }

    private static bool HasExitOnEnd(StrictYamlNode process) =>
        process.Field("availability")?.Field("exit_on_end") is { Kind: StrictYamlKind.Scalar } node
        && string.Equals(node.Text, "true", StringComparison.Ordinal);

    private static bool IsApp(KeyValuePair<string, StrictYamlNode> process) =>
        string.Equals(process.Key, ProcessComposeParser.AppProcess, StringComparison.Ordinal) && HasExitOnEnd(process.Value);

    private static bool IsServer(StrictYamlNode process) => process.Field("readiness_probe") is not null;

    private static bool WaitsForCompletion(StrictYamlNode process, string name) =>
        process.Field("depends_on")?.Field(name)?.Field("condition") is { Kind: StrictYamlKind.Scalar } node
        && string.Equals(node.Text, "process_completed_successfully", StringComparison.Ordinal);
}
