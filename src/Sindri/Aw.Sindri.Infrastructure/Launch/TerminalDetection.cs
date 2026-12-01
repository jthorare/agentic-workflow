namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>The detection <c lang="text">sindri launch init</c> runs, and the launcher runs in memory when there is no launcher.json (launcher spec §4).</summary>
internal static class TerminalDetection
{
    /// <summary>No GUI session: print; else on macOS the registered default terminal (a .command file opens in Warp when Warp is that default); else on Linux the terminal <c lang="text">$TERM_PROGRAM</c> names in terminals.json, then <c lang="text">$TERMINAL</c>, then <c lang="text">x-terminal-emulator</c> (a resolved Warp keeps the <c lang="text">warp</c> kind); else Warp when present, because nothing else resolved; else the first of terminals.json on the login PATH; else print. The default terminal comes first (owner, 2026-11-30).</summary>
    /// <param name="inputs">The environment and probes.</param>
    /// <param name="cancellationToken">Cancels the PATH probes.</param>
    /// <returns>The choice and why.</returns>
    internal static async ValueTask<DetectedTerminal> Detect(DetectionInputs inputs, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        if (!ViewerProcess.HasGuiSession(inputs.GetEnv, inputs.IsMac))
        {
            return new DetectedTerminal("print", "print", Template: null, "no GUI session");
        }

        if (inputs.IsMac)
        {
            return new DetectedTerminal("default-terminal", "Default terminal", Template: null, "macOS opens .command files in the registered default terminal");
        }

        if (await FromLinuxEnvironment(inputs, cancellationToken).ConfigureAwait(false) is { } resolved)
        {
            return resolved;
        }

        if (await inputs.WarpPresent(cancellationToken).ConfigureAwait(false))
        {
            return Warp("Warp is installed and no other terminal resolved");
        }

        foreach (var template in inputs.Templates)
        {
            if (await inputs.OnPath(template.Bin, cancellationToken).ConfigureAwait(false))
            {
                return Exec(template, "first one on the login PATH");
            }
        }

        return new DetectedTerminal("print", "print", Template: null, "no terminal found");
    }

    /// <summary><c lang="text">$TERM_PROGRAM</c>, then <c lang="text">$TERMINAL</c>, then <c lang="text">x-terminal-emulator</c>; a Warp among them keeps the warp kind.</summary>
    private static async ValueTask<DetectedTerminal?> FromLinuxEnvironment(DetectionInputs inputs, CancellationToken cancellationToken)
    {
        var named = inputs.GetEnv("TERM_PROGRAM");
        if (IsWarp(named))
        {
            return Warp("from $TERM_PROGRAM");
        }

        if (named is { Length: > 0 } && inputs.Templates.FirstOrDefault(t => t.TermProgram.Contains(named, StringComparer.OrdinalIgnoreCase)) is { } current)
        {
            return Exec(current, "from $TERM_PROGRAM");
        }

        return await FromTerminalEnv(inputs, cancellationToken).ConfigureAwait(false);
    }

    /// <summary><c lang="text">$TERMINAL</c> then <c lang="text">x-terminal-emulator</c>: terminals.json's template when the program is one it knows, else the xterm-style argv most terminals accept.</summary>
    private static async ValueTask<DetectedTerminal?> FromTerminalEnv(DetectionInputs inputs, CancellationToken cancellationToken)
    {
        if (inputs.GetEnv("TERMINAL") is { Length: > 0 } named && await inputs.OnPath(named, cancellationToken).ConfigureAwait(false))
        {
            var program = Path.GetFileName(named);
            if (IsWarp(program))
            {
                return Warp("from $TERMINAL");
            }

            return inputs.Templates.FirstOrDefault(t => string.Equals(t.Bin, program, StringComparison.Ordinal)) is { } known
                ? Exec(known, "from $TERMINAL")
                : Exec(Generic(named, program), "from $TERMINAL");
        }

        const string Alternatives = "x-terminal-emulator";
        return await inputs.OnPath(Alternatives, cancellationToken).ConfigureAwait(false) ? Exec(Generic(Alternatives, Alternatives), "x-terminal-emulator is on the login PATH") : null;
    }

    private static bool IsWarp(string? name) => name is not null && (string.Equals(name, "WarpTerminal", StringComparison.Ordinal) || string.Equals(name, "warp", StringComparison.Ordinal) || string.Equals(name, "warp-terminal", StringComparison.Ordinal));

    private static DetectedTerminal Warp(string reason) => new("warp", "Warp", Template: null, reason);

    private static TerminalTemplate Generic(string bin, string name) => new(name, name, bin, [], [bin, "-T", "{title}", "-e", "{cmd...}"]);

    private static DetectedTerminal Exec(TerminalTemplate template, string reason) => new("exec-template", template.Name, template, reason);
}
