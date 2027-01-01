namespace Aw.Hooks.Core.Model;

/// <summary>Final provider-formatted process exit code and standard streams.</summary>
/// <param name="ExitCode">Process exit code ('0' or '2').</param>
/// <param name="Stdout">Text written to standard output (empty string on Claude neutral allow).</param>
/// <param name="Stderr">Text written to standard error.</param>
public sealed record EncodedHookOutput(int ExitCode, string Stdout, string Stderr);
