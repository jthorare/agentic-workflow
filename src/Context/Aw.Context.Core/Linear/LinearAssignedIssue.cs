using Aw.Context.Core.Sources;

namespace Aw.Context.Core.Linear;

/// <summary>One open issue assigned to the key's user.</summary>
/// <param name="Id">The issue's immutable uuid.</param>
/// <param name="Identifier">The current key, such as ENG-12; it changes when the issue moves to another team.</param>
/// <param name="Title">The current title.</param>
/// <param name="StateName">The workflow state's name.</param>
/// <param name="StateType">The workflow state's type word (triage, backlog, unstarted, started).</param>
public sealed record LinearAssignedIssue(ExternalId Id, string Identifier, string Title, string? StateName, string StateType);
