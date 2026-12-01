using Avalonia;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Context.Whole;
using Aw.Sindri.Ui.Views.Controls;

namespace Aw.Sindri.Ui.Views.Context.Whole;

internal sealed partial class WholeMapView
{
    private Rect? _zoomBox;     // the box of the last zoom the view made (a search, an answer), kept while the camera stays on it
    private ZoomView _zoomView;   // the view that zoom landed on
    private Size _zoomStage;      // the stage it was fitted on

    private void OnFitRequested(object? sender, EventArgs e)
    {
        _zoomBox = null;
        WholeCanvas.Fit();
    }

    private void OnZoomRequested(object? sender, ValueEventArgs<WholeRect> e)
    {
        var box = new Rect(e.Value.X - 24, e.Value.Y - 24, e.Value.Width + 48, e.Value.Height + 48);
        WholeCanvas.FitBounds(box);
        (_zoomBox, _zoomView, _zoomStage) = (box, WholeCanvas.Target, WholeCanvas.FitStage);
    }

    // A zoom the view made stays on its box while the stage resizes; a camera the person moved (or a new world, or a fit) forgets it.
    private void KeepZoom(Rect box, Size stage)
    {
        if (ZoomView.ZoomNeedsRefit(_zoomView, _zoomStage, WholeCanvas.Target, stage))
        {
            WholeCanvas.FitBounds(box);
            (_zoomView, _zoomStage) = (WholeCanvas.Target, stage);
        }
        else if (WholeCanvas.Target != _zoomView)
        {
            _zoomBox = null;
        }
    }
}
