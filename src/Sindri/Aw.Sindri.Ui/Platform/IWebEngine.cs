namespace Aw.Sindri.Ui.Platform;

/// <summary>The system's web engine, which shows a page of an app on this computer in the Workshop (issue 7046). A head with none hands the app none.</summary>
public interface IWebEngine
{
    /// <summary>What to install before a page can show, as one sentence; null when the engine is ready.</summary>
    public string? Missing { get; }

    /// <summary>Opens a page with nothing in it yet.</summary>
    /// <param name="mayOpen">Asked before every navigation: the first one, a redirect, a link, a frame and a new window. False cancels it,
    /// and the page tells <see cref="WebPageStep.Refused"/>. The engine asks on a thread of its own, so it only answers: it changes nothing and waits for nothing.</param>
    /// <returns>The page, which the caller closes.</returns>
    public IWebPage Open(Func<Uri, bool> mayOpen);
}
