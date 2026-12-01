using Avalonia;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Context.Whole;
using Aw.Sindri.Ui.Views.Controls;

namespace Aw.Sindri.Ui.Views.Context.Whole;

/// <summary>The concept Map tab's canvas of the stage (<see cref="WholeMapView"/>, continued; #4830): its own camera, fitted to the cut map and left alone once the person moves it.</summary>
internal sealed partial class WholeMapView
{
    private bool _conceptFitted;
    private ZoomView _conceptFitView;   // the view the last fit set: a view still equal to it is one the person has not moved

    /// <summary>Gets the pannable canvas of the concept's Map tab.</summary>
    internal ZoomBorder ConceptCanvas => WholeConceptMapCanvas;

    /// <summary>Gets the world the concept's Map tab canvas holds.</summary>
    internal WholeMapCanvas ConceptWorld => WholeConceptMapWorld;

    private void WireConceptMap()
    {
        WholeConceptMapWorld.UseConceptMap = true;
        WholeConceptMapCanvas.PropertyChanged += (_, e) =>
        {
            if (e.Property == ZoomBorder.ViewProperty)
            {
                ConceptViewChanged();
            }
        };
        WholeConceptMapCanvas.SizeChanged += (_, _) => ArrangeConceptMap();
        WholeConceptMapCanvas.Clicked += (_, e) => WholeConceptMapWorld.Click(e.GetPosition(WholeConceptMapWorld));
    }

    // A new cut map is fitted from scratch; the tab shown again re-reads the stage it now has.
    private void OnConceptMapChanged(string? property)
    {
        if (string.Equals(property, nameof(WholeMapViewModel.ConceptMapGeometry), StringComparison.Ordinal))
        {
            _conceptFitted = false;
            ArrangeConceptMap();
        }
        else if (string.Equals(property, nameof(WholeMapViewModel.IsConceptMapReady), StringComparison.Ordinal))
        {
            ArrangeConceptMap();
        }

        WholeConceptMapWorld.InvalidateVisual();
    }

    private void ArrangeConceptMap()
    {
        if (_map?.ConceptMapGeometry is not { } geometry)
        {
            return;
        }

        var world = new Rect(geometry.World.X, geometry.World.Y, geometry.World.Width, geometry.World.Height);
        WholeConceptMapCanvas.WorldBounds = world;
        WholeConceptMapWorld.InvalidateMeasure();
        var stage = WholeConceptMapCanvas.FitStage;
        if (stage.Width <= 0 || stage.Height <= 0 || world.Width <= 0 || world.Height <= 0)
        {
            return;
        }

        var fit = Math.Min(stage.Width / world.Width, stage.Height / world.Height);
        (WholeConceptMapCanvas.MinZoom, WholeConceptMapCanvas.MaxZoom) = WholeMapViewModel.ZoomLimits(fit);
        if (!_conceptFitted || (WholeConceptMapCanvas.View == _conceptFitView && !WholeConceptMapCanvas.IsMoving))
        {
            _conceptFitted = true;
            WholeConceptMapCanvas.SetView(ZoomView.Fit(stage, world, new ZoomRange(WholeMapViewModel.FirstOpenFloor, WholeMapViewModel.MaxScale)));
            _conceptFitView = WholeConceptMapCanvas.View;
        }

        ConceptViewChanged();
    }

    // The zoom and the part of the world on screen, so the canvas draws only that.
    private void ConceptViewChanged()
    {
        var view = WholeConceptMapCanvas.View;
        var size = WholeConceptMapCanvas.Bounds.Size;
        WholeConceptMapWorld.Scale = view.Scale;
        WholeConceptMapWorld.Viewport = view.Scale > 0 ? new Rect(-view.X / view.Scale, -view.Y / view.Scale, size.Width / view.Scale, size.Height / view.Scale) : default;
    }

    private void OnConceptMapRetry(object? sender, RoutedEventArgs e) => _map?.RetryConceptMap();
}
