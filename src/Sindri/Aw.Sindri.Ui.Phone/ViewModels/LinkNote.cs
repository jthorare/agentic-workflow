using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>What stands under a link that didn't open on the phone.</summary>
internal sealed class LinkNote : ObservableObject
{
    /// <summary>Gets why it didn't open and its address, or null.</summary>
    public string? Unopened
    {
        get;
        private set => Set(ref field, value);
    }

    /// <summary>A link was tapped.</summary>
    /// <param name="address">The page or the file.</param>
    /// <param name="open">Hands a page to the phone; says whether it opened.</param>
    /// <returns>The task.</returns>
    internal Task Open(Uri address, Func<Uri, CancellationToken, Task<bool>> open) => throw new NotSupportedException();
}
