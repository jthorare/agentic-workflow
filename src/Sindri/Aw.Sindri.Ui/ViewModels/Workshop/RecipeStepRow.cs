namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>One of the four steps of the setup guide.</summary>
/// <param name="Text">Its number and name.</param>
/// <param name="Current">True for the step the person is at.</param>
internal sealed record RecipeStepRow(string Text, bool Current)
{
    /// <summary>What a screen reader says.</summary>
    public string Name => Current ? Text + ", current step" : Text;
}
