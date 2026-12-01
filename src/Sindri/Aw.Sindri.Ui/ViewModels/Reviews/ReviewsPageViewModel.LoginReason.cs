namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The login prompt says why the connection gave no login and offers the fix for that reason (#2936).</summary>
internal sealed partial class ReviewsPageViewModel
{
#pragma warning disable CA1822, MA0041 // stubs until the words are in
    /// <summary>What the page is for; shown on every login prompt.</summary>
    public string LoginPageLine => string.Empty;

    /// <summary>Why the login is missing, with the connection's name.</summary>
    public string LoginReasonLine => string.Empty;

    /// <summary>True when the prompt offers Reconnect GitHub.</summary>
    public bool ShowReconnect => false;

    /// <summary>The Reconnect button's words.</summary>
    public string ReconnectText => string.Empty;

    /// <summary>True when the prompt offers Retry.</summary>
    public bool ShowRetry => false;

    /// <summary>The Retry button's words.</summary>
    public string RetryText => string.Empty;

    /// <summary>True when the prompt shows the typed login box.</summary>
    public bool ShowLoginField => true;

    /// <summary>The words over the typed login box.</summary>
    public string LoginFieldLabel => string.Empty;

    /// <summary>The typed login box's placeholder.</summary>
    public string LoginPlaceholder => string.Empty;
#pragma warning restore CA1822, MA0041

    /// <summary>Reconnect GitHub was pressed.</summary>
    internal void PressReconnect() => _ = _url;

    /// <summary>Retry was pressed.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>When the answer is shown.</returns>
    internal Task PressRetry(CancellationToken cancellationToken) => Task.FromResult(_url).WaitAsync(cancellationToken);
}
