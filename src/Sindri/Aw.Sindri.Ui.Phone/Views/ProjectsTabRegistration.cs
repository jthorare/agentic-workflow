using System.Runtime.CompilerServices;
using Aw.Sindri.Ui.Phone.Projects;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>Puts the Projects page in its place on the bar. It stands beside the views, because a view model knows none (ARCH-CYCLE-001).</summary>
internal static class ProjectsTabRegistration
{
#pragma warning disable CA2255 // why: the registry is filled before the first tab is made, and the app has no other place that names every tab's feature
    [ModuleInitializer]
    internal static void Register() =>
        PhoneTabRegistry.Override(PhoneTabId.Projects, static () => new("Projects", static c => new ProjectsViewModel(c), static () => new ProjectsView()));
#pragma warning restore CA2255
}
