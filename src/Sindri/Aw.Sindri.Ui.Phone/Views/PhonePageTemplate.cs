using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: HomeView.axaml makes it, which the analyzer cannot see
/// <summary>The view of a <see cref="PhonePage"/>: what the page says makes it, bound to the page's view model.</summary>
internal sealed class PhonePageTemplate : IDataTemplate
#pragma warning restore MA0182
{
    /// <summary>Gets or sets a value indicating whether this makes what stands beside the computer, not the page itself.</summary>
    public bool IsBeside { get; set; }

    public bool Match(object? data) => data is PhonePage;

    public Control? Build(object? param)
    {
        if (param is not PhonePage page)
        {
            return null;
        }

        var view = IsBeside ? (Control?)page.Beside?.Invoke() ?? new Panel() : (Control)page.View();
        view.DataContext = page.Model;
        return view;
    }
}
