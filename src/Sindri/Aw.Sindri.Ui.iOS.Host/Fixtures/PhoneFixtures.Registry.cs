namespace Aw.Sindri.Ui.iOS.Host.Fixtures;

internal static partial class PhoneFixtures
{
    internal static void Register(IEnumerable<Screen> screens)
    {
        foreach (var screen in screens)
        {
            _all.Add(screen.Name, screen.Make);
        }
    }
}
