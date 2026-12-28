using System.Globalization;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>The environment of a step. It starts empty, so no sign-in, token or setting of Sindri or of the session that started Sindri reaches the app.</summary>
internal static class WorkshopEnvironment
{
    /// <summary>The variable that holds the run's id in every process of the run.</summary>
    internal const string Mark = "SINDRI_WORKSHOP_RUN";

    private static readonly HashSet<string> _passed = new(StringComparer.Ordinal) { "PATH", "HOME", "USER", "LOGNAME", "SHELL", "LANG", "LANGUAGE", "TMPDIR", "TZ" };

    /// <summary>What a step may get of Sindri's own variables.</summary>
    /// <param name="environment">Reads one of them.</param>
    /// <returns>Those that are set.</returns>
    internal static IReadOnlyDictionary<string, string> Read(Func<string, string?> environment) =>
        _passed.Concat(["LC_ALL", "LC_CTYPE"]).Select(name => KeyValuePair.Create(name, environment(name) ?? string.Empty)).Where(static p => p.Value.Length > 0).ToDictionary(StringComparer.Ordinal);

    /// <summary>The variables of a step.</summary>
    /// <param name="parent">Sindri's own.</param>
    /// <param name="settings">The step's settings, or null.</param>
    /// <param name="port">The server's port, or null for a command.</param>
    /// <param name="run">The run's id.</param>
    /// <returns>All its variables.</returns>
    internal static IReadOnlyDictionary<string, string> Of(IReadOnlyDictionary<string, string> parent, IReadOnlyDictionary<string, string>? settings, int? port, string run)
    {
        var all = parent.Where(static p => _passed.Contains(p.Key) || p.Key.StartsWith("LC_", StringComparison.Ordinal)).ToDictionary(StringComparer.Ordinal);
        all["HOST"] = "127.0.0.1";   // many dev servers read it; the check of the port is what holds

        // why: dotnet's build servers outlive the step and serve other worktrees too, so a stop would end them in the middle of another build
        (all["MSBUILDDISABLENODEREUSE"], all["UseSharedCompilation"], all["DOTNET_CLI_USE_MSBUILD_SERVER"]) = ("1", "false", "0");
        foreach (var (name, value) in settings ?? new Dictionary<string, string>(StringComparer.Ordinal))
        {
            all[name] = value;
        }

        if (port is { } own)
        {
            all["PORT"] = own.ToString(CultureInfo.InvariantCulture);
        }

        all[Mark] = run;
        return all;
    }
}
