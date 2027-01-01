using System.Runtime.CompilerServices;
using Aw.Sindri.Ui.Phone.Reviews;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>Puts the Reviews page in its place on the bar. It stands beside the views, because a view model knows none (ARCH-CYCLE-001).</summary>
internal static class ReviewsTabRegistration
{
#pragma warning disable CA2255 // why: the registry is filled before the first tab is made, and the app has no other place that names every tab's feature
    [ModuleInitializer]
    internal static void Register() => PhoneTabRegistry.Override(PhoneTabId.Reviews, static () => new("Reviews", Make, static () => new ReviewsView()));
#pragma warning restore CA2255

    private static ReviewsViewModel Make(PhoneTabContext context)
    {
        var tab = new ReviewsViewModel(context);
        context.ReviewRequested = tab.OpenPr;
        return tab;
    }
}
