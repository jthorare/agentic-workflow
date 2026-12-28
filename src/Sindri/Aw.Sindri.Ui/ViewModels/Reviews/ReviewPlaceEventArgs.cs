namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The list's row to put the focus on.</summary>
/// <param name="reference">"owner/name#42".</param>
internal sealed class ReviewPlaceEventArgs(string reference) : EventArgs
{
    /// <summary>"owner/name#42".</summary>
    public string Ref { get; } = reference;
}
