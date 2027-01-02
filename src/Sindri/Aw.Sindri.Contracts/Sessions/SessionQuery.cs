namespace Aw.Sindri.Contracts.Sessions;

/// <summary>What GET /sessions is asked for; every part optional. The Agents page filters in the app over one unfiltered read, so it sends none.</summary>
/// <param name="Provider">Only this provider.</param>
/// <param name="State">Only this state.</param>
/// <param name="Repo">Only this repo.</param>
/// <param name="InWorkflow">Only sessions in (true) or outside (false) a workflow.</param>
/// <param name="Board">Only the sessions on this board: Sindri decides which (a repo's default board holds its repo's sessions, a project or custom board only those linked to its cards), the app applies no rule of its own (issue 5537).</param>
public sealed record SessionQuery(string? Provider = null, string? State = null, string? Repo = null, bool? InWorkflow = null, string? Board = null);
