namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What one failure screen says.</summary>
/// <param name="Tone">The mark's colour.</param>
/// <param name="Mark">The mark's character.</param>
/// <param name="Title">What happened.</param>
/// <param name="Lines">What it means and what to do, one paragraph each.</param>
/// <param name="Buttons">The buttons, top to bottom. Exactly one is primary.</param>
/// <param name="Code">A line to type on the computer, or null.</param>
internal sealed record FailureCard(PhoneTone Tone, string Mark, string Title, IReadOnlyList<string> Lines, IReadOnlyList<FailureButton> Buttons, string? Code = null);
