using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.LiveWall;

/// <summary>One pane's pill.</summary>
/// <param name="Name">What it says.</param>
/// <param name="Tone">The colour of its dot.</param>
/// <param name="IsSelected">True for the pane that shows.</param>
/// <param name="Select">Shows it.</param>
internal sealed record WallPill(string Name, PhoneTone Tone, bool IsSelected, PhoneCommand Select);
