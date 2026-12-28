using Aw.Sindri.Ui.Phone.Platform;
using CoreAnimation;
using ObjCRuntime;

namespace Aw.Sindri.Ui.iOS.Host.Adapters;

/// <summary>The cover as plain UIKit views, one over each window. UIKit shows them without a frame from the app.</summary>
/// <param name="canvas">The app's canvas colour in the light look and in the dark one.</param>
#pragma warning disable CA1001 // why: one object for as long as the app runs; each view is disposed as it comes down
internal sealed class CoverViews(Func<(Avalonia.Media.Color Light, Avalonia.Media.Color Dark)> canvas) : ICoverSurface
#pragma warning restore CA1001
{
    private readonly List<UIView> _covers = [];

    /// <inheritdoc />
    public void EndEditing() => UIView.PerformWithoutAnimation(() =>
    {
        // why: Avalonia's keyboard belongs to a responder that is no view, which a window's EndEditing doesn't find; this goes to whoever has it
        var resign = new Selector("resignFirstResponder");
        _ = UIApplication.SharedApplication.SendAction(resign, target: null, sender: null, forEvent: null);
        foreach (var window in Windows())
        {
            _ = window.EndEditing(force: true);
        }
    });

    /// <inheritdoc />
    public void Raise() => UIView.PerformWithoutAnimation(() =>
    {
        var (light, dark) = canvas();
        // why: the phone can change its look while the app is away, so UIKit picks the colour each time it draws the cover
        var color = UIColor.FromDynamicProvider(traits => Paint(traits.UserInterfaceStyle == UIUserInterfaceStyle.Dark ? dark : light));
        foreach (var window in Windows())
        {
            var cover = new UIView(window.Bounds)
            {
                BackgroundColor = color,
                // why: folding the phone while the app is away resizes the window
                AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight,
                // why: VoiceOver reads nothing beside it
                AccessibilityViewIsModal = true,
            };
            window.AddSubview(cover);
            _covers.Add(cover);
        }
    });

    /// <inheritdoc />
    public void Lower()
    {
        foreach (var cover in _covers)
        {
            cover.RemoveFromSuperview();
            cover.Dispose();
        }

        _covers.Clear();
    }

    /// <inheritdoc />
    public Task NextTick()
    {
        var ticked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        CADisplayLink? link = null;
#pragma warning disable CA2000 // why: the run loop holds it until its one call invalidates it
        link = CADisplayLink.Create(() =>
        {
            link!.Invalidate(); // why: it is set below, and it can't call before it is on the run loop
            _ = ticked.TrySetResult();
        });
#pragma warning restore CA2000
        link.AddToRunLoop(NSRunLoop.Main, NSRunLoopMode.Common);
        return ticked.Task;
    }

    private static UIColor Paint(Avalonia.Media.Color color) => UIColor.FromRGB(color.R, color.G, color.B);

    private static List<UIWindow> Windows() => [.. UIApplication.SharedApplication.ConnectedScenes.ToArray().OfType<UIWindowScene>().SelectMany(static scene => scene.Windows)];
}
