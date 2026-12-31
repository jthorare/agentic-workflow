namespace Aw.Sindri.Contracts.Reviews;

/// <summary>POST /sindri/reviews/login's answer.</summary>
/// <param name="Login">The saved login.</param>
public sealed record ReviewLoginSaved(string Login);
