using Aw.Hooks.Core.Model;

namespace Aw.Hooks.Features.Protocol;

/// <summary>Parsed 'aw-hook' command line (either an event dispatch or the PR 1–2 'exec' bridge).</summary>
/// <param name="IsExec">True for 'aw-hook exec ...', false for 'aw-hook &lt;event&gt; ...'.</param>
/// <param name="Options">Parsed execution options (provider, event, raw, sandbox, exclude, hook tag).</param>
/// <param name="ScriptPath">Target script path when <paramref name="IsExec"/> is true.</param>
/// <param name="ScriptArguments">Discrete arguments passed to the bridged script.</param>
public sealed record ParsedHookCommand(
    bool IsExec,
    HookExecutionOptions Options,
    string? ScriptPath,
    IReadOnlyList<string> ScriptArguments);
