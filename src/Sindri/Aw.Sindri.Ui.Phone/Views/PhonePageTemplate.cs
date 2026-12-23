using Aw.Sindri.Ui.Phone.ViewModels;
using Avalonia.Controls;
using Avalonia.Controls.Templates;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: HomeView.axaml makes it, which the analyzer cannot see
/// <summary>The view of a <see cref="PhonePage"/>: what the page says makes it, bound to the page's view model.</summary>
internal sealed class PhonePageTemplate : IDataTemplate
#pragma warning restore MA0182
{
    public bool Match(object? data) => data is PhonePage;

    public Control? Build(object? param)
    {
        if (param is not PhonePage page)
        {
            return null;
        }

        var view = (Control)page.View();
        view.DataContext = page.Model;
        return view;
    }
}
