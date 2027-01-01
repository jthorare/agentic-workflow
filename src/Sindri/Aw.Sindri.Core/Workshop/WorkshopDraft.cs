namespace Aw.Sindri.Core.Workshop;

/// <summary>A workshop file that Sindri drafted from the files of a checkout (issue 6114). Nothing is written and nothing ran.</summary>
/// <param name="Plan">The drafted steps, held to the same rules as a written file.</param>
/// <param name="From">The files the steps come from, relative to the checkout.</param>
/// <param name="Notes">What a person checks before the file is written, one line each.</param>
/// <param name="Exists">True when the checkout already has a workshop file; then nothing can be written.</param>
public sealed record WorkshopDraft(WorkshopPlan Plan, IReadOnlyList<string> From, IReadOnlyList<string> Notes, bool Exists);
