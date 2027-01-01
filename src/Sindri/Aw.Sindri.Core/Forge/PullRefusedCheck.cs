namespace Aw.Sindri.Core.Forge;

/// <summary>A failed check the forge would not run again.</summary>
/// <param name="Name">The check.</param>
/// <param name="Why">The forge's own words.</param>
public sealed record PullRefusedCheck(string Name, string Why);
