using System.Globalization;
using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>The environment of a step. It starts empty, so no sign-in, token or setting of Sindri or of the session that started Sindri reaches the app.</summary>
internal static class WorkshopEnvironment
{
    /// <summary>The variable that holds the run's id in every process of the run.</summary>
    internal const string Mark = "SINDRI_WORKSHOP_RUN";

    private static readonly HashSet<string> _passed = new(StringComparer.Ordinal) { "PATH", "HOME", "USER", "LOGNAME", "SHELL", "LANG", "LANGUAGE", "TMPDIR", "TZ" };
    private static readonly HashSet<string> _protected = new(StringComparer.OrdinalIgnoreCase) { "HOST", "MSBUILDDISABLENODEREUSE", "UseSharedCompilation", "DOTNET_CLI_USE_MSBUILD_SERVER" };

    /// <summary>Whether a step's explicit environment may set <paramref name="name"/>.</summary>
    internal static bool MaySetStepEnv(string name) => !_protected.Contains(name) && WorkshopVariables.MaySet(name);

    /// <summary>What a step may get of Sindri's own variables.</summary>
    /// <param name="environment">Reads one of them.</param>
    /// <returns>Those that are set.</returns>
    internal static IReadOnlyDictionary<string, string> Read(Func<string, string?> environment) =>
        _passed.Concat(["LC_ALL", "LC_CTYPE"]).Select(name => KeyValuePair.Create(name, environment(name) ?? string.Empty)).Where(static p => p.Value.Length > 0).ToDictionary(StringComparer.Ordinal);

    /// <summary>The variables of a step.</summary>
    /// <param name="parent">Sindri's own filtered parent variables.</param>
    /// <param name="step">The step being started.</param>
    /// <param name="settings">The step's settings/env_file values, or null.</param>
    /// <param name="ports">All pre-allocated server ports for the run, keyed by step name.</param>
    /// <param name="run">The run's id.</param>
    /// <returns>All variables for the step.</returns>
    internal static IReadOnlyDictionary<string, string> Of(
        IReadOnlyDictionary<string, string> parent,
        WorkshopStep step,
        IReadOnlyDictionary<string, string>? settings,
        IReadOnlyDictionary<string, int> ports,
        string run)
    {
        var all = parent.Where(static p => _passed.Contains(p.Key) || p.Key.StartsWith("LC_", StringComparison.Ordinal)).ToDictionary(StringComparer.Ordinal);
        if (all.GetValueOrDefault("HOME") is { Length: > 0 } home)
        {
            all["PATH"] = AugmentPath(all.GetValueOrDefault("PATH"), home, Directory.Exists);
        }

        all["HOST"] = "127.0.0.1";   // many dev servers read it; the check of the port is what holds

        // why: dotnet's build servers outlive the step and serve other worktrees too, so a stop would end them in the middle of another build
        (all["MSBUILDDISABLENODEREUSE"], all["UseSharedCompilation"], all["DOTNET_CLI_USE_MSBUILD_SERVER"]) = ("1", "false", "0");

        ApplySettings(all, settings);
        var stepPorts = BuildStepPorts(ports);
        ApplyStepEnv(all, step.Env, stepPorts);
        foreach (var (name, value) in stepPorts)
        {
            all[name] = value;
        }

        if (ports.TryGetValue(step.Name, out var own))
        {
            all["PORT"] = own.ToString(CultureInfo.InvariantCulture);
        }

        all[Mark] = run;
        return all;
    }

    /// <summary>Applies run-level observability defaults without overriding any variable already present in <paramref name="env"/>.</summary>
    /// <param name="env">The step's resolved environment.</param>
    /// <param name="defaults">Optional default variables to add if unset.</param>
    /// <returns>The combined environment.</returns>
    internal static IReadOnlyDictionary<string, string> WithDefaults(IReadOnlyDictionary<string, string> env, IReadOnlyDictionary<string, string>? defaults)
    {
        if (defaults is null || defaults.Count == 0)
        {
            return env;
        }

        var merged = new Dictionary<string, string>(env, StringComparer.Ordinal);
        foreach (var (name, value) in defaults)
        {
            _ = merged.TryAdd(name, value);
        }

        return merged;
    }

    /// <summary>Appends ~/.bun/bin, ~/.cargo/bin, and ~/.local/bin to PATH when present on disk and not already included.</summary>
    internal static string AugmentPath(string? current, string home, Func<string, bool> directoryExists)
    {
        var entries = string.IsNullOrEmpty(current) ? [] : current.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).ToList();
        var seen = new HashSet<string>(entries.Select(TrimTrailingSeparator), StringComparer.Ordinal);
        string[] extras = [Path.Combine(home, ".bun", "bin"), Path.Combine(home, ".cargo", "bin"), Path.Combine(home, ".local", "bin")];
        foreach (var dir in extras)
        {
            if (directoryExists(dir) && seen.Add(TrimTrailingSeparator(dir)))
            {
                entries.Add(dir);
            }
        }

        return string.Join(Path.PathSeparator, entries);
    }

    private static string TrimTrailingSeparator(string path) => path.TrimEnd(Path.DirectorySeparatorChar);

    private static void ApplySettings(Dictionary<string, string> all, IReadOnlyDictionary<string, string>? settings)
    {
        if (settings is null)
        {
            return;
        }

        foreach (var (name, value) in settings)
        {
            if (string.Equals(name, "PORT", StringComparison.OrdinalIgnoreCase) || _protected.Contains(name))
            {
                continue;
            }

            all[name] = value;
        }
    }

    private static Dictionary<string, string> BuildStepPorts(IReadOnlyDictionary<string, int> ports)
    {
        var map = new Dictionary<string, string>(ports.Count, StringComparer.Ordinal);
        foreach (var (name, port) in ports)
        {
            map[WorkshopStep.PortVariable(name)] = port.ToString(CultureInfo.InvariantCulture);
        }

        return map;
    }

    private static void ApplyStepEnv(Dictionary<string, string> all, IReadOnlyDictionary<string, string>? env, IReadOnlyDictionary<string, string> stepPorts)
    {
        if (env is null)
        {
            return;
        }

        foreach (var (name, raw) in env)
        {
            if (!MaySetStepEnv(name))
            {
                continue;
            }

            var value = raw;
            foreach (var (portVar, portText) in stepPorts)
            {
                value = value.Replace("${" + portVar + "}", portText, StringComparison.Ordinal);
            }

            all[name] = value;
        }
    }
}
