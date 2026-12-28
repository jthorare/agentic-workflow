using Avalonia.Controls;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>Speaks the marked texts of one view.</summary>
/// <param name="view">The view.</param>
/// <param name="voice">What speaks.</param>
/// <param name="covered">Whether the app is covered now.</param>
internal sealed class SpokenMarks(Control view, PhoneVoice voice, Func<bool> covered)
{
    /// <summary>Looks at what the marked texts say now.</summary>
    internal void Look()
    {
        _ = (view, voice, covered);
    }
}
