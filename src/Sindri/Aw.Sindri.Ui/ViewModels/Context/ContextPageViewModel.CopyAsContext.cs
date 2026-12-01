namespace Aw.Sindri.Ui.ViewModels.Context;

/// <summary>Copy as context (<see cref="ContextPageViewModel"/>, continued): the answer as plain text for an agent prompt (#2974).</summary>
internal sealed partial class ContextPageViewModel
{
    private string _askedQuestion = string.Empty;   // the question the shown answer belongs to; the box may be edited since

    /// <summary>The button's word.</summary>
    public string CopyAsContextName { get; } = Labels.ContextCopyAsContext;

    /// <summary>Whether there is an answer to copy.</summary>
    public bool CanCopyAsContext => HasAnswerFiles;

    /// <summary>Puts the question, the answer's files with their reasons and the tests on the clipboard.</summary>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>When the clipboard holds the text.</returns>
    internal async Task CopyAsContext(CancellationToken cancellationToken = default)
    {
        if (!CanCopyAsContext)
        {
            return;
        }

        _ = await Ports.Clipboard.SetText(ContextText.Build(_askedQuestion, AnswerFiles, AnswerTests), cancellationToken).ConfigureAwait(true);
    }
}
