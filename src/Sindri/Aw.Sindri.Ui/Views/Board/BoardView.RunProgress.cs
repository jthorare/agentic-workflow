using System.ComponentModel;
using Avalonia.Threading;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Views.Board;

/// <summary>1-second live elapsed-time and heartbeat-age timer for active workflow runs on <see cref="BoardView"/>.</summary>
internal sealed partial class BoardView
{
    private readonly DispatcherTimer _runProgressTick = new() { Interval = TimeSpan.FromSeconds(1) };
    private BoardHubViewModel? _runProgressHub;

    private void WireRunProgressTimer()
    {
        _runProgressTick.Tick += (_, _) => Hub?.TickRunProgress();
        DataContextChanged += (_, _) => BindRunProgressHub(Hub);
        DetachedFromVisualTree += (_, _) => _runProgressTick.Stop();
    }

    private void BindRunProgressHub(BoardHubViewModel? hub)
    {
        _runProgressHub?.PropertyChanged -= OnRunProgressHubChanged;

        _runProgressHub = hub;
        if (_runProgressHub is not null)
        {
            _runProgressHub.PropertyChanged += OnRunProgressHubChanged;
            _runProgressTick.IsEnabled = _runProgressHub.HasActiveWorkflowRun;
        }
        else
        {
            _runProgressTick.Stop();
        }
    }

    private void OnRunProgressHubChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(BoardHubViewModel.HasActiveWorkflowRun), StringComparison.Ordinal))
        {
            _runProgressTick.IsEnabled = _runProgressHub?.HasActiveWorkflowRun == true;
        }
    }
}
