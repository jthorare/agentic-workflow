namespace Aw.Hooks.Core.Model;

/// <summary>Result of validating a script path against the installed hooks directory.</summary>
/// <param name="Allowed">True when the script exists and resolves inside the allowed hooks root.</param>
/// <param name="ResolvedPath">Canonical resolved path when allowed, else null.</param>
/// <param name="FailOpenCause">Allowlisted fail-open cause when rejected.</param>
/// <param name="ErrorMessage">Human-readable rejection detail.</param>
public sealed record ScriptResolution(bool Allowed, string? ResolvedPath, string? FailOpenCause, string? ErrorMessage);
