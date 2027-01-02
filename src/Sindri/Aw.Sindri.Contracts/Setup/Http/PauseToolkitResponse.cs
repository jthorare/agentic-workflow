namespace Aw.Sindri.Contracts.Setup.Http;

/// <summary>The toolkit after a pause.</summary>
/// <param name="Name">The toolkit name.</param>
/// <param name="State">Where it stands now.</param>
public sealed record PauseToolkitResponse(string Name, ToolkitState State);
