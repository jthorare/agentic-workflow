using Aw.Sindri.Ui.ViewModels.Shell;

namespace Aw.Sindri.Ui.ViewModels.Setup;

/// <summary>Starting Sindri from the list (<see cref="SetupViewModel"/>, continued).</summary>
internal sealed partial class SetupViewModel
{
    /// <summary>The shell's start of Sindri, for the button the checklist shows when nothing answers; null when the app can't start it.</summary>
    public SindriStartViewModel? Starter
    {
        get;
        internal set
        {
            field = value;
            if (value is not null)
            {
                value.PropertyChanged += (_, e) =>
                {
                    if (string.Equals(e.PropertyName, nameof(SindriStartViewModel.NeedsCommand), StringComparison.Ordinal))
                    {
                        OnChanged(nameof(ShowsStartCommand));
                    }
                };
            }
        }
    }

    /// <summary>True when the checklist can start Sindri itself (a button).</summary>
    public bool CanStart => Starter is not null;

    /// <summary>True when the person has to start it: the app can't, or its try did not work; the command shows.</summary>
    public bool ShowsStartCommand => Starter?.NeedsCommand ?? true;
}
