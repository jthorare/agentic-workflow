namespace Aw.Sindri.Core.Boards;

/// <summary>One workflow that applying a shared board saves.</summary>
/// <param name="Slug">The workflow's name on this computer.</param>
/// <param name="Changed">Whether it gets a new revision; the same content writes none.</param>
public sealed record AppliedWorkflow(string Slug, bool Changed);
