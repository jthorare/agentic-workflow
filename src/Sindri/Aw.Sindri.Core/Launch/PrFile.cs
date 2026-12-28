namespace Aw.Sindri.Core.Launch;

/// <summary>One file a pull request's head changes against its base.</summary>
/// <param name="Path">The path; untrusted text.</param>
/// <param name="Diff">Its diff; empty when it was not read.</param>
/// <param name="Binary">True when git shows no text of the change.</param>
public sealed record PrFile(string Path, string Diff, bool Binary = false);
