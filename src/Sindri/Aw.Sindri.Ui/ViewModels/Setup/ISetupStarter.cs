using System.ComponentModel;

namespace Aw.Sindri.Ui.ViewModels.Setup;

/// <summary>What the checklist needs from the app's start of Sindri. The shell's start card implements it, so this namespace doesn't use the shell's.</summary>
internal interface ISetupStarter : INotifyPropertyChanged
{
    /// <summary>True when the person may have to start it in a terminal: the program is missing or it did not start.</summary>
    public bool NeedsCommand { get; }
}
