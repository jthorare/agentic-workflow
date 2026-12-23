namespace Aw.Sindri.Ui.ViewModels.NeedsYou;

/// <summary>The heading above a workflow's failed runs (<see cref="NeedsYouRowViewModel"/>, continued).</summary>
internal sealed partial class NeedsYouRowViewModel
{
    /// <summary>"watch · 3 failed runs" above the first of a workflow's failed runs on Home; empty on every other row.</summary>
    public string GroupHeading
    {
        get;
        internal set
        {
            Set(ref field, value);
            OnChanged(nameof(HasGroupHeading));
        }
    } = "";

    /// <summary>True when <see cref="GroupHeading"/> shows.</summary>
    public bool HasGroupHeading => GroupHeading.Length > 0;
}
