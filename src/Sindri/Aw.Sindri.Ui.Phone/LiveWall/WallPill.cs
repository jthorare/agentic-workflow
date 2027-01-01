using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.LiveWall;

/// <summary>One pane's pill.</summary>
/// <param name="Name">What it says.</param>
/// <param name="State">The session's state in words, for a screen reader.</param>
/// <param name="Tone">The colour of its dot.</param>
/// <param name="IsSelected">True for the pane that shows.</param>
/// <param name="Select">Shows it.</param>
internal sealed record WallPill(string Name, string State, PhoneTone Tone, bool IsSelected, PhoneCommand Select);
