namespace Aw.Sindri.Contracts.Setup.Http;

/// <summary>The calls, newest first.</summary>
/// <param name="Calls">The calls.</param>
public sealed record ListToolkitCallsResponse(IReadOnlyList<ToolkitCall> Calls);
