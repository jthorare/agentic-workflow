namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>One choice in the "+ Add board" Linear project picker ("None (manual board)" or a Linear project; issue 5524).</summary>
/// <param name="Key">The Linear project key ('linear:project/&lt;id&gt;' or attached 'prj_...'), or null for a manual board.</param>
/// <param name="Name">The project's clean display name (empty for None).</param>
/// <param name="Label">The formatted ComboBox label (name + short key).</param>
internal sealed record BoardProjectChoice(string? Key, string Name, string Label)
{
    /// <summary>The default option: create a manual board with no Linear project link.</summary>
    internal static BoardProjectChoice None { get; } = new(Key: null, Name: string.Empty, Label: Labels.BoardProjectNone);

    /// <summary>The key of <see cref="Mine"/>: not a project key.</summary>
    internal const string AssignedKey = "assignedToMe";

    /// <summary>The connected Linear user's open assigned issues, across projects.</summary>
    internal static BoardProjectChoice Mine { get; } = new(AssignedKey, Labels.BoardAssignedToMe, Labels.BoardAssignedToMe);
}
