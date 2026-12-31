namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>
/// The five lines every handoff carries (control-plane hardening PR 2, #5511): what a session needs to pick the work up cold after a model or session switch. Each line is one line of text, 1 to
/// <c>MaxLine</c> characters with no control character. The brief is untrusted text like the prompt, so it is stored whole and never public.
/// </summary>
/// <param name="Goal">What the work is for.</param>
/// <param name="CurrentState">Where it stands now.</param>
/// <param name="OpenFiles">The files the next session opens first.</param>
/// <param name="NextAction">The one thing to do next.</param>
/// <param name="Blockers">What stops it, or 'none'.</param>
public sealed record ColdSwitchBrief(string Goal, string CurrentState, string OpenFiles, string NextAction, string Blockers);
