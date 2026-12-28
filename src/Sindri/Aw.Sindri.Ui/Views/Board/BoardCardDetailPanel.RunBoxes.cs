using System.ComponentModel;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Views.Board;

/// <summary>The run's scrolling boxes in the side rail (<see cref="BoardCardDetailPanel"/>, continued; issue 6809). One pair serves every card, so
/// another card or another run starts at the top, while news of the same run keeps the place.</summary>
internal sealed partial class BoardCardDetailPanel
{
    private BoardCardViewModel? _boxesCard;
    private (string? Card, string? Run) _boxesShow;

    private void FollowRunBoxes()
    {
        _boxesCard?.PropertyChanged -= OnBoxesCardChanged;
        _boxesCard = Hub?.SelectedCard;
        _boxesCard?.PropertyChanged += OnBoxesCardChanged;
        ShowRunBoxes();
    }

    private void OnBoxesCardChanged(object? sender, PropertyChangedEventArgs e) => ShowRunBoxes();

    private void ShowRunBoxes()
    {
        var shown = (_boxesCard?.Id, _boxesCard?.LatestRunId);
        if (shown != _boxesShow)
        {
            _boxesShow = shown;
            DetailStopScroll.Offset = default;
            DetailRunStepsScroll.Offset = default;
        }
    }
}
