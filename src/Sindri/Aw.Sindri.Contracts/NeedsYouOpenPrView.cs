namespace Aw.Sindri.Contracts;

/// <summary>A pull request an 'open' target names.</summary>
/// <param name="Url">Its address.</param>
/// <param name="Number">Its number.</param>
public sealed record NeedsYouOpenPrView(string? Url = null, int? Number = null);
