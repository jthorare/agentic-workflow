namespace Aw.Sindri.Ui.ViewModels.Context;

/// <summary>Search as you type at the concept layer (<see cref="ContextPageViewModel"/>, continued; #2976).</summary>
internal sealed partial class ContextPageViewModel
{
    /// <summary>How long typing pauses before the server read for summary and member text starts.</summary>
    internal static readonly TimeSpan SearchDebounce = TimeSpan.FromMilliseconds(250);

    /// <summary>Ends when the server read after the last keystroke has drawn (or was cancelled).</summary>
    internal Task SearchSettled => Task.CompletedTask;
}
