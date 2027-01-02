namespace Aw.Sindri.Contracts.Setup.Http;

/// <summary>A toolkit Sindri knows: its folder, state, the source hash of its last good build and its manifest.</summary>
/// <param name="Name">The toolkit name, also the name of its folder.</param>
/// <param name="Dir">The toolkit's folder.</param>
/// <param name="State">Where it stands.</param>
/// <param name="SourceHash">The hash of the source the last good build used; null before one.</param>
/// <param name="BuiltAt">When that build finished; null before one.</param>
/// <param name="Manifest">The manifest read after that build; null before one.</param>
/// <param name="CreatedBy">Who made the toolkit: a person or an agent session.</param>
public sealed record Toolkit(
    string Name,
    string Dir,
    ToolkitState State,
    string? SourceHash,
    DateTimeOffset? BuiltAt,
    ToolkitManifest? Manifest,
    string CreatedBy);
