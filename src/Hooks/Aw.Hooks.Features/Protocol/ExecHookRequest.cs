using Aw.Hooks.Core.Model;

namespace Aw.Hooks.Features.Protocol;

/// <summary>Request to run a legacy canonical hook script through the PR 1–2 'aw-hook exec' bridge.</summary>
/// <param name="RawStdin">Raw JSON payload read from standard input.</param>
/// <param name="Options">Parsed execution options.</param>
/// <param name="ScriptPath">Bare script name or absolute path (must resolve inside the installed hooks directory).</param>
/// <param name="ScriptArguments">Discrete script arguments passed via 'ArgumentList'.</param>
public sealed record ExecHookRequest(
    string RawStdin,
    HookExecutionOptions Options,
    string ScriptPath,
    IReadOnlyList<string> ScriptArguments);
