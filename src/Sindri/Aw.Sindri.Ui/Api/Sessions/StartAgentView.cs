namespace Aw.Sindri.Ui.Api.Sessions;

/// <summary>An agent that can be started, and whether it is ready on the computer.</summary>
/// <param name="Id">The wire id.</param>
/// <param name="Label">Its name.</param>
/// <param name="Installed">Whether the computer has it.</param>
/// <param name="SignedIn">Whether it is signed in there.</param>
/// <param name="SignInCommand">What to run on the computer to sign in, or null.</param>
internal sealed record StartAgentView(string Id, string Label, bool Installed, bool SignedIn, string? SignInCommand = null);
