using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>One custom button of the review bar (#5525 R3).</summary>
internal sealed class ReviewActionButtonViewModel
{
    internal ReviewActionButtonViewModel(ReviewActionPref action)
    {
        Action = action;
    }

    /// <summary>The saved definition.</summary>
    internal ReviewActionPref Action { get; }

    /// <summary>The button's words.</summary>
    public string Label => Action.Label;

    /// <summary>The screen-reader name: "Run Checkout".</summary>
    public string AutomationName => Labels.ReviewActionName(Action.Label);

    /// <summary>The command or workflow slug, shown as the tooltip.</summary>
    public string Tip => Action.Command;
}
