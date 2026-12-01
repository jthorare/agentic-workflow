namespace Aw.Meta.Core.HookCosts;

/// <summary>How many calls ended with one exit code.</summary>
/// <param name="Rc">The exit code; null when the record had none.</param>
/// <param name="Calls">The calls.</param>
public sealed record HookRcCount(int? Rc, int Calls);
