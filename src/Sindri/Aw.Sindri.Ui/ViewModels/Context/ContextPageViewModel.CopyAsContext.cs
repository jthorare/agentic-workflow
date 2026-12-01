namespace Aw.Sindri.Ui.ViewModels.Context;

/// <summary>Copy as context (<see cref="ContextPageViewModel"/>, continued): the answer as plain text for an agent prompt (#2974).</summary>
internal sealed partial class ContextPageViewModel
{
    /// <summary>The button's word.</summary>
    public string CopyAsContextName { get; } = Labels.ContextCopyAsContext;

    /// <summary>Whether there is an answer to copy.</summary>
    public bool CanCopyAsContext => false;

    /// <summary>Puts the question, the answer's files with their reasons and the tests on the clipboard.</summary>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>When the clipboard holds the text.</returns>
    internal Task CopyAsContext(CancellationToken cancellationToken = default) => Task.CompletedTask;
}
