namespace Aw.Sindri.Ui.ViewModels.Context;

/// <summary>Search as you type at the concept layer (<see cref="ContextPageViewModel"/>, continued; #2976).</summary>
internal sealed partial class ContextPageViewModel
{
    /// <summary>How long typing pauses before the server read for summary and member text starts.</summary>
    internal static readonly TimeSpan SearchDebounce = TimeSpan.FromMilliseconds(250);

    private readonly TypingPause _typing = new();

    /// <summary>Ends when the server read after the last keystroke has drawn (or was cancelled).</summary>
    internal Task SearchSettled { get; private set; } = Task.CompletedTask;

    // A keystroke: the loaded concepts filter by name now, and the server read (summary and member text) starts once typing pauses; its extra hits append.
    private void TypedAtConcepts(string text)
    {
        Concepts.TypeSearch(text);
        ChangedConcepts();
        SearchSettled = ReadAfterPause(_typing.Next());
    }

    private void CancelTyping() => _typing.Cancel();

    private async Task ReadAfterPause(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(SearchDebounce, Ports.Clock, cancellationToken).ConfigureAwait(true);
            await Submit(cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // why: a newer keystroke or a cleared box took over
        }
    }
}
