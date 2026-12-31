namespace Aw.Sindri.Contracts.Reviews;

/// <summary>One CI run on the head.</summary>
public sealed record ReviewRunView(string Name, string App, string Status, string? Conclusion, string Sha7, string Url);
