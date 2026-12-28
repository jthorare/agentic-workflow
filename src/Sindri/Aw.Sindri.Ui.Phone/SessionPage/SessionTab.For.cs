using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.SessionPage;

internal sealed partial class SessionTab
{
    internal static SessionTab For(PhoneTabContext context, WallTarget target) => throw new NotSupportedException($"{context}{target}");
}
