namespace Aw.Sindri.Ui.ViewModels;

/// <summary>A sheet's content that can hold typed text. The shell replaces no sheet that holds some.</summary>
internal interface ITypedSheet
{
    /// <summary>True when replacing it would lose something typed.</summary>
    public bool HoldsTypedText { get; }

    /// <summary>Asks its discard question.</summary>
    public void AskToDiscard()
    {
        // a sheet with no question only has to be seen
    }
}
