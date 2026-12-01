using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.ViewModels.Projects;

/// <summary>The Projects page (<see cref="ProjectsPageViewModel"/>, continued): Try again after a failed read or a failing source (issue 3063).</summary>
internal sealed partial class ProjectsPageViewModel
{
    /// <summary>The Try again button's words.</summary>
#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    public string RetryText => Labels.TryAgain;
#pragma warning restore CA1822, MA0041

    /// <summary>True when the last read failed or a source is failing: Try again shows.</summary>
    public bool ShowsRetry { get; private set => Set(ref field, value); }

    /// <summary>The failed read's reason and code, for the tooltip; empty when the last read worked.</summary>
    public string ErrorDetail { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Reads the list again.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that completes when the list is shown.</returns>
    internal async Task Retry(CancellationToken cancellationToken)
    {
        if (_url is not { } url)
        {
            return;
        }

        try
        {
            await Read(url, cancellationToken).ConfigureAwait(true);
        }
        catch (HttpRequestException e)
        {
            Fail(SindriUiErrors.Unreachable.With(e.Message));
        }
    }
}
