using Aw.Sindri.Contracts.Home.Http;

namespace Aw.Sindri.Contracts.Setup.Http;

/// <summary>One plain-words line of what a profile allows, for the profile step's preview.</summary>
/// <param name="Kind">repo, service, allows or limit.</param>
/// <param name="Text">The sentence.</param>
public sealed record SetupPreviewLine(string Kind, string Text);
