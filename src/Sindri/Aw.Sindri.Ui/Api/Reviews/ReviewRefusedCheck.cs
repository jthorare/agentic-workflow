namespace Aw.Sindri.Ui.Api.Reviews;

/// <summary>A failed check GitHub would not run again.</summary>
/// <param name="Name">The check.</param>
/// <param name="Why">GitHub's words.</param>
internal sealed record ReviewRefusedCheck(string Name, string Why);
