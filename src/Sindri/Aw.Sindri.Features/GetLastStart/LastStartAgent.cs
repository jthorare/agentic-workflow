using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.GetLastStart;

/// <summary>An agent a start can run, and whether this computer can run it now: the answer of the check the start itself makes.</summary>
/// <param name="Id">The agent id, as POST /sindri/sessions takes it.</param>
/// <param name="Label">What a person calls it.</param>
/// <param name="Installed">Whether its executable is found.</param>
/// <param name="SignedIn">Whether it has a credential.</param>
/// <param name="SignInCommand">What the owner runs on the computer to fix it.</param>
public sealed record LastStartAgent(AgentId Id, string Label, bool Installed, bool SignedIn, string SignInCommand);
