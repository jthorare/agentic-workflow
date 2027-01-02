using Aw.Sindri.Contracts.Reviews;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Reviews;

/// <summary>Asks for the owner's GitHub login: without it Sindri can't tell which pull requests wait on them.</summary>
internal sealed class ReviewLoginViewModel : ObservableObject
{
    private readonly PhoneTabContext _context;
    private readonly Func<Task> _reload;

    internal ReviewLoginViewModel(PhoneTabContext context, Func<Task> reload)
    {
        (_context, _reload) = (context, reload);
        Save = new PhoneCommand(Send);
    }

    public string? Text { get; private set => Set(ref field, value); }

    /// <summary>Gets or sets the login as typed.</summary>
    public string Login
    {
        get;
        set
        {
            Set(ref field, value ?? string.Empty);
            OnChanged(nameof(CanSave));
        }
    } = string.Empty;

    public string? Problem { get; private set => Set(ref field, value); }

    public bool CanSave => Login.Trim().Length > 0;

    public string Hint => _context.BiometricGate.Guidance ?? $"{_context.BiometricGate.Label} to save it.";

    public PhoneCommand Save { get; }

    internal void Show(ReviewLoginPromptView? prompt)
    {
        Text = prompt is null ? null : UntrustedText.Block(prompt.Text);
        if (Login.Length == 0 && prompt?.Suggested is { } suggested)
        {
            Login = suggested;
        }
    }

    private async Task Send()
    {
        // why: taken before the owner check, so that the yes is for the name that was there when it was tapped
        var login = Login.Trim();
        Problem = null;
        if (login.Length == 0)
        {
            return;
        }

        var target = new WriteTarget(login, ShortSha: null, "Save your GitHub login");
        if (await _context.BiometricGate.Confirm(target, CancellationToken.None).ConfigureAwait(true) is null)
        {
            Problem = ReviewWords.NotConfirmed(_context.BiometricGate);
            return;
        }

        var saved = await _context.Api.SaveReviewLogin(_context.Address(), new ReviewLoginSave(login), CancellationToken.None).ConfigureAwait(true);
        if (saved.IsError)
        {
            Problem = ReviewWords.Failed(_context, saved.Error);
            return;
        }

        await _reload().ConfigureAwait(true);
    }
}
