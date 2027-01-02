namespace Aw.Sindri.Contracts.Setup;

/// <summary>One plain-words line of what the profile allows.</summary>
/// <param name="Kind">repo, service, allows or limit.</param>
/// <param name="Text">The sentence.</param>
public sealed record SetupPreviewLineView(string Kind, string Text);
