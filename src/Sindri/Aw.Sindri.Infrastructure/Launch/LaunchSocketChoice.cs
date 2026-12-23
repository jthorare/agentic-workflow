namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>The tmux socket of this run, decided once: everything that names it reads this (issue 5792).</summary>
/// <param name="Own">The name that belongs to the home.</param>
/// <param name="Used">The name this run uses.</param>
internal sealed record LaunchSocketChoice(string Own, string Used);
