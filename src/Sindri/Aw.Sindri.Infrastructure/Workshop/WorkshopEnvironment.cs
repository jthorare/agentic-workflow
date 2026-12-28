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

    /// <summary>Whether a settings file may set a variable. PATH, the loader's and perl's decide which program runs, and the person approved the program.</summary>
    /// <param name="name">The variable.</param>
    /// <returns>True when it may.</returns>
    internal static bool MaySet(string name) =>
        name is not ("PATH" or Mark) && !name.StartsWith("LD_", StringComparison.Ordinal) && !name.StartsWith("DYLD_", StringComparison.Ordinal) && !name.StartsWith("PERL", StringComparison.Ordinal);

    /// <summary>The variables of a step.</summary>
    /// <param name="parent">Sindri's own.</param>
    /// <param name="settings">The step's settings.</param>
    /// <param name="port">The server's port, or null for a command.</param>
    /// <param name="run">The run's id.</param>
    /// <returns>All its variables.</returns>
    internal static IReadOnlyDictionary<string, string> Of(IReadOnlyDictionary<string, string> parent, IReadOnlyDictionary<string, string> settings, int? port, string run)
    {
        var all = parent.Where(static p => _passed.Contains(p.Key) || p.Key.StartsWith("LC_", StringComparison.Ordinal)).ToDictionary(StringComparer.Ordinal);
        all["HOST"] = "127.0.0.1";   // many dev servers read it; the check of the port is what holds
        foreach (var (name, value) in settings)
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
