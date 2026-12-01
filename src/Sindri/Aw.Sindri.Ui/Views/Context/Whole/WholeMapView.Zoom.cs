using System.Runtime.InteropServices;
using Avalonia;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Context.Whole;
using Aw.Sindri.Ui.Views.Controls;

namespace Aw.Sindri.Ui.Views.Context.Whole;

internal sealed partial class WholeMapView
{
    [StructLayout(LayoutKind.Auto)]
    private readonly record struct KeptZoom(Rect Box, ZoomView View);

    private KeptZoom? _kept;      // the last zoom the view made (a search, an answer): its box and the view it landed on, kept while the camera stays on it
    private Size _zoomStage;      // the stage it was fitted on

    private void OnFitRequested(object? sender, EventArgs e)
    {
        _kept = null;
        WholeCanvas.Fit();
    }

    private void OnZoomRequested(object? sender, ValueEventArgs<WholeRect> e)
    {
        var box = new Rect(e.Value.X - 24, e.Value.Y - 24, e.Value.Width + 48, e.Value.Height + 48);
        WholeCanvas.FitBounds(box);
        _kept = new KeptZoom(box, WholeCanvas.Target);
        _zoomStage = WholeCanvas.FitStage;
    }

    // A zoom the view made stays on its box while the stage resizes; a camera the person moved (or a new world, or a fit) forgets it.
    private void KeepZoom(KeptZoom kept, Size stage)
    {
        if (ZoomView.ZoomNeedsRefit(kept.View, _zoomStage, WholeCanvas.Target, stage))
        {
            WholeCanvas.FitBounds(kept.Box);
            _kept = kept with { View = WholeCanvas.Target };
            _zoomStage = stage;
        }
        else if (WholeCanvas.Target != kept.View)
        {
            _kept = null;
        }
    }
}
