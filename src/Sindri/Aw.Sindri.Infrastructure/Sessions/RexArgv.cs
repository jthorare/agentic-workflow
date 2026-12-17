namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>
/// Every argument list Sindri gives the `rex` CLI, in one place. Each starts with --autostart=false (Sindri never starts a Rex server) and --timeout 3s. A block or session id
/// has passed <see cref="Core.Sessions.RexBlockId"/> before it gets here, so it is never a flag. `version`, `block inspect` and `focus` were checked on rex 1.0.2 (boards spec D6,
/// review R3-07). `capture`, `send` and `send-key` are the shapes the boards packet (PR 4) names; they were not run against a real rex on the box that wrote them, so a
/// shape that differs is fixed here and nowhere else.
/// </summary>
internal static class RexArgv
{
    private static readonly string[] _common = ["--autostart=false", "--timeout", "3s"];

    /// <summary>`rex version`: the probe that a Rex server answers (1.0.2 has no --version).</summary>
    internal static string[] Version() => [.. _common, "version"];

    /// <summary>`rex block inspect &lt;block&gt; --json`: the block's facts (<see cref="RexBlockFacts"/>).</summary>
    internal static string[] Inspect(string block) => [.. _common, "block", "inspect", block, "--json"];

    /// <summary>`rex focus -s &lt;session&gt; -b &lt;block&gt;`: Open in Rex.</summary>
    internal static string[] Focus(string session, string block) => [.. _common, "focus", "-s", session, "-b", block];

    /// <summary>`rex capture &lt;block&gt;`: the block's screen on standard output, one row per line.</summary>
    internal static string[] Capture(string block) => [.. _common, "capture", block];

    /// <summary>`rex send &lt;block&gt;`: types the text given on standard input, so typed text is never an argument and can't be read as a flag.</summary>
    internal static string[] Send(string block) => [.. _common, "send", block];

    /// <summary>`rex send-key &lt;block&gt; &lt;key&gt;`: one named key, by the names of <see cref="Core.Launch.TerminalKeys"/> (Enter, Escape, C-c).</summary>
    internal static string[] SendKey(string block, string key) => [.. _common, "send-key", block, key];
}
