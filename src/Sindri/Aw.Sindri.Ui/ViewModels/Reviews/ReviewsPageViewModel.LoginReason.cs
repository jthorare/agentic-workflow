using Aw.Sindri.Ui.Api.Reviews;
using Aw.Sindri.Ui.Navigation;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The login prompt says why the connection gave no login and offers the fix for that reason (#2936).</summary>
internal sealed partial class ReviewsPageViewModel
{
    private ReviewLoginPromptView? _prompt;

    // The connection's name and the reason; a prompt with no connection (or from an older server) is the plain typed box.
    private (string? Connection, string Reason) Why => _prompt is { Connection: { Length: > 0 } c } ? (c, _prompt.Reason ?? "none") : (null, "none");

#pragma warning disable CA1822, MA0041 // fixed words are properties because the view binds them
    /// <summary>What the page is for; shown on every login prompt.</summary>
    public string LoginPageLine => Labels.ReviewsLoginPageLine;

    /// <summary>Why the login is missing, with the connection's name; the prompt's own heading when no connection is named.</summary>
    public string LoginReasonLine => Why switch
    {
        (null, _) => LoginHeading,
        (var c, "signIn") => Labels.ReviewsLoginSignIn(c),
        (var c, "unreachable") => Labels.ReviewsLoginUnreachable(c),
        (var c, "unsupportedHost") => Labels.ReviewsLoginUnsupportedHost(c),
        (var c, _) => Labels.ReviewsLoginUnread(c),
    };

    /// <summary>True when the prompt offers Reconnect GitHub: the connection exists and signing in again can fix it.</summary>
    public bool ShowReconnect => Why is (not null, "none" or "signIn");

    /// <summary>The Reconnect button's words.</summary>
    public string ReconnectText => Labels.ReviewsReconnect;

    /// <summary>True when the prompt offers Retry: GitHub didn't answer.</summary>
    public bool ShowRetry => Why.Reason == "unreachable";

    /// <summary>The Retry button's words: "Retrying…" while its read runs.</summary>
    public string RetryText => IsRetrying ? Labels.ReviewsRetrying : Labels.ReviewsRetry;

    /// <summary>True when the prompt shows the typed login box: not when only signing in again or retrying can fix it.</summary>
    public bool ShowLoginField => Why.Reason is not ("signIn" or "unreachable");

    /// <summary>The words over the typed login box.</summary>
    public string LoginFieldLabel => ShowReconnect ? Labels.ReviewsLoginOrType : Why.Connection is null ? Labels.ReviewsLoginFieldName : Labels.ReviewsLoginType;

    /// <summary>The typed login box's placeholder.</summary>
    public string LoginPlaceholder => Labels.ReviewsLoginPlaceholder;

#pragma warning restore CA1822, MA0041

    /// <summary>Reconnect GitHub was pressed: opens the connection that gave no login.</summary>
    internal void PressReconnect()
    {
        if (Why.Connection is { } name && DeepLink.TryParse("connection/" + name, out var link))
        {
            ConnectRequested?.Invoke(this, new ReviewOpenRequestedEventArgs(link));
        }
    }

    /// <summary>Retry was pressed: reads the list again.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>When the answer is shown.</returns>
    internal Task PressRetry(CancellationToken cancellationToken) => Retry(cancellationToken);

    private void ShowLoginReason(ReviewLoginPromptView? prompt)
    {
        _prompt = prompt;
        foreach (var name in (string[])[nameof(LoginReasonLine), nameof(ShowReconnect), nameof(ShowRetry), nameof(ShowLoginField), nameof(LoginFieldLabel)])
        {
            OnChanged(name);
        }
    }
}
