using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The board's GitHub control (<see cref="BoardHubViewModel"/>, continued).</summary>
internal sealed partial class BoardHubViewModel
{
    /// <summary>The call to action's words.</summary>
    public string ConnectText { get; } = Labels.BoardConnectGithub;

    /// <summary>Asks for the Connections page.</summary>
    internal void RequestConnect() => ConnectRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>The call to action was pressed.</summary>
    /// <param name="cancellationToken">Cancels the calls.</param>
    /// <returns>A task that ends when the board shows the answer.</returns>
    internal Task PressConnect(CancellationToken cancellationToken)
    {
        RequestConnect();
        return Task.CompletedTask.WaitAsync(cancellationToken);
    }

    // No GitHub source, or one that can't be used: the call to action, with why when there is a source. It takes the place of the pill, the only control that turns the filter off, so the filter goes off.
    private void ShowSource(ComposedBoardView composed)
    {
        ShowsConnect = composed.Github is not { Usable: true };
        SourceText = composed.Github is { Usable: false } github ? Labels.BoardGithubStale(github.LastCode) : string.Empty;
        if (ShowsConnect)
        {
            SetRadar(on: false);
        }
    }
}
