namespace Aw.Sindri.Core.Workshop.Multiverse;

/// <summary>A semantic user interaction recorded on the Master Driver for replay across Multiverse branch worlds.</summary>
/// <param name="Kind">Action kind (click or type).</param>
/// <param name="Target">Ranked semantic locator (never blind coordinates).</param>
/// <param name="Text">Optional text payload when <paramref name="Kind"/> is type.</param>
public sealed record MultiverseAction(string Kind, SemanticTarget Target, string? Text = null);
