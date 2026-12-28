namespace Aw.Sindri.Features.GetLastStart;

/// <summary>A repo a start can run in: its name only, never its folder.</summary>
/// <param name="Name">The repo name, as POST /sindri/sessions takes it.</param>
/// <param name="Onboarded">Whether setup counts the repo as done.</param>
public sealed record LastStartRepo(string Name, bool Onboarded);
