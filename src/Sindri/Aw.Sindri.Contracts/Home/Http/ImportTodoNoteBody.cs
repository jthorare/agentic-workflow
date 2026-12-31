namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>The body of POST /sindri/todos/note/import (todo spec §4.4): the vault and the note the caller saw, and the importable count they saw; no count is a dry run. A missing vault or note reads as empty, so the service refuses it as SND-TODO-002.</summary>
/// <param name="Vault">The vault name.</param>
/// <param name="Note">The note path inside it.</param>
/// <param name="ExpectOpen">The importable open count; null for a dry run.</param>
/// <param name="DryRun">True to count and write nothing even when a count is given.</param>
public sealed record ImportTodoNoteBody(string? Vault = null, string? Note = null, int? ExpectOpen = null, bool DryRun = false);
