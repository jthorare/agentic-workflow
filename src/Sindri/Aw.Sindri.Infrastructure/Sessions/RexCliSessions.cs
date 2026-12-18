using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>
/// <see cref="IRexSessions"/> over the `rex` CLI (boards spec D6, review R3-07). The block id is checked with <see cref="RexBlockId"/> again here, so it can't start with '-' and is never a flag. `rex` is found and run by
/// <see cref="RexCli"/> (a safe PATH, the full path). Three calls (<see cref="RexArgv"/>), each with --autostart=false (Sindri never starts a Rex server) and --timeout 3s:
/// `rex version` (the probe: 1.0.2 has no --version), `rex block inspect &lt;block&gt; --json` (its top-level 'session_id'), then `rex focus -s &lt;session&gt; -b &lt;block&gt;`. Any other ending is SND-BOARD-005.
/// </summary>
/// <param name="runner">Runs `rex`.</param>
/// <param name="environment">Reads an environment variable (PATH).</param>
/// <param name="systemFolders">The folders after the inherited PATH; null: <see cref="RexCli.SystemFolders"/> (a test passes none).</param>
internal sealed class RexCliSessions(IToolRunner runner, Func<string, string?> environment, IReadOnlyList<string>? systemFolders = null) : IRexSessions
{
    private readonly RexCli _cli = new(runner, environment, systemFolders);

    public ValueTask<Result<string>> Focus(string block, CancellationToken cancellationToken)
    {
        if (!RexBlockId.IsValid(block))
        {
            return ValueTask.FromResult<Result<string>>(Unavailable("the block id is not a Rex id"));
        }

        var rex = _cli.Locate();
        return ValueTask.FromResult(rex is null ? Unavailable("rex is not installed (fix: install the Rex app and its CLI)") : Run(rex, block, cancellationToken));
    }

    /// <summary>The PATH `rex` is looked up on and run with (<see cref="RexCli.SafePath"/>).</summary>
    /// <param name="inherited">This process's PATH, or null.</param>
    /// <param name="system">The folders that follow it; null: <see cref="RexCli.SystemFolders"/>.</param>
    /// <returns>The folders, in order.</returns>
    internal static IReadOnlyList<string> SafePath(string? inherited, IReadOnlyList<string>? system = null) => RexCli.SafePath(inherited, system);

    private static Error Unavailable(string why) => SindriErrors.RexUnavailable.With($"{why} (fix: open the Rex app, or use the card's >_ Peek terminal)");

    private Result<string> Run(RexBinary rex, string block, CancellationToken cancellationToken)
    {
        if (!_cli.Answers(rex, cancellationToken))
        {
            return Unavailable("the Rex server did not answer `rex version`");
        }

        if (_cli.Inspect(rex, block, cancellationToken) is not { } facts)
        {
            return Unavailable("Rex gave no session for that block");
        }

        if (_cli.Call(rex, RexArgv.Focus(facts.Session, block), standardInput: null, cancellationToken) is null)
        {
            return Unavailable("Rex could not focus that block");
        }

        // Best-effort: switch the Rex desktop client to the block's session/window so Open in Rex actually jumps there.
        if (facts.Owner is { Length: > 0 } owner)
        {
            _ = _cli.Call(rex, RexArgv.SelectSession(owner, facts.Session, facts.Window), standardInput: null, cancellationToken);
        }

        return facts.Session;
    }
}
