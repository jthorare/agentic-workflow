namespace Aw.Sindri.Ui.ViewModels.Home;

/// <summary>The row a key or a click on the Home list asked for (peek, open or actions).</summary>
/// <param name="row">The row.</param>
internal sealed class HomeRowEventArgs(HomeRowItem row) : EventArgs
{
    /// <summary>The row.</summary>
    public HomeRowItem Row { get; } = row;
}
