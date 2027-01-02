namespace Aw.Hooks.Features.Install;

/// <summary>What one install run did.</summary>
/// <param name="Lines">What changed, for stdout.</param>
/// <param name="Failures">One line per agent that failed, for stderr; the others were still done.</param>
public sealed record InstallHooksResult(IReadOnlyList<string> Lines, IReadOnlyList<string> Failures);
