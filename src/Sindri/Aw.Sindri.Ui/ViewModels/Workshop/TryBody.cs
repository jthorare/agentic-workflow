namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>What the page lists under its heading.</summary>
/// <param name="Steps">The steps.</param>
/// <param name="Changes">What differs from the approved steps.</param>
/// <param name="Lines">The last lines of a step.</param>
internal sealed record TryBody(IReadOnlyList<TryStepRow> Steps, IReadOnlyList<string> Changes, string Lines);
