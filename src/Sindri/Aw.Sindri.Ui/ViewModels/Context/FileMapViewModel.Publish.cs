using Aw.Kernel;

namespace Aw.Sindri.Ui.ViewModels.Context;

/// <summary>The Files view after a map is published (#3675): read again on a newer version, and the refusal said in product words.</summary>
internal sealed partial class FileMapViewModel
{
    /// <summary>What the page says of a map build in progress ("The map is still building · 2 of 5 sources"), or null when none is known; the page sets it.</summary>
    internal Func<string?>? BuildingLine { get; set; }

    /// <summary>After every event: reads the folder again when the stored map moved to another version or the last read ended in a refusal.</summary>
    /// <param name="api">The control plane's address.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>When the answer is shown.</returns>
    internal async Task Refresh(Uri api, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(api);
        if (IsLoading)
        {
            return;
        }

        var status = await Ports.Api.MapStatus(api, anchor: null, cancellationToken).ConfigureAwait(true);
        if (status.IsError)
        {
            if (HasProblem)
            {
                await Opened(cancellationToken).ConfigureAwait(true);   // the build's progress in the words moves on
            }

            return;
        }

        var number = status.Value.Version.Number;
        var moved = _mapNumber is { } seen && seen != number;
        _mapNumber = number;
        if (moved || HasProblem)
        {
            await Opened(cancellationToken).ConfigureAwait(true);
        }
    }

    // The refusal in product words: no command line to run; a first build says it is still building, with the page's progress.
    private string Said(Error error) =>
        string.Equals(error.Code, "SND-CONTEXT-030", StringComparison.Ordinal) && BuildingLine?.Invoke() is { Length: > 0 } building
            ? building
            : Labels.ContextProblem(error.Code, error.Message);
}
