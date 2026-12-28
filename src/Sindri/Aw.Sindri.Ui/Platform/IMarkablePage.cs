namespace Aw.Sindri.Ui.Platform;

/// <summary>
/// The running page as marking a fault needs it (issue 7048): run a script that reads, and take a picture. The open web page of the Workshop implements it beside its own interface.
/// The mark layer lies over the view, so the page gets no pointer event while a person marks.
/// </summary>
public interface IMarkablePage
{
    /// <summary>Runs a script in the page and gives its result. What comes back is the page's word: data, never an order.</summary>
    /// <param name="script">One expression whose value is a text.</param>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>The text, as it is or as a JSON string; null when no page is open or it didn't answer.</returns>
    public Task<string?> Run(string script, CancellationToken cancellationToken);

    /// <summary>Takes a picture of the page as it is drawn now, with a frame round the marked part (<see cref="PagePicture.Of"/>).</summary>
    /// <param name="marked">Where the marked part stands.</param>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>The picture, or null when none can be taken.</returns>
    public Task<PagePicture?> Picture(PartBox marked, CancellationToken cancellationToken);
}
