namespace Aw.Hooks.Tests.Install;

/// <summary>What one 'aw-hook' run returned.</summary>
internal sealed record InstallRun(int Exit, string Out, string Error);
