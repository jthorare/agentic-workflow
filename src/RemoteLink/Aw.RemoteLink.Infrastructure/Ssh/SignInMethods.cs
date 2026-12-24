using Aw.RemoteLink.Core;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace Aw.RemoteLink.Infrastructure.Ssh;

/// <summary>
/// The sign-in methods of one open. A password is offered as 'password' and as the answer to a 'keyboard-interactive' question that hides what is typed
/// (a Mac asks that way). It remembers whether the computer took a password at all, so "wrong password" and "takes no passwords" are told apart without reading
/// the library's messages.
/// </summary>
internal sealed class SignInMethods : IDisposable
{
    private readonly PrivateKeyAuthenticationMethod? _key;
    private readonly PasswordAuthenticationMethod? _password;
    private readonly KeyboardInteractiveAuthenticationMethod? _questions;
    private volatile bool _asked;

    internal SignInMethods(string user, SshSignIn signIn)
    {
        if (signIn.Signer is { } signer)
        {
            _key = new PrivateKeyAuthenticationMethod(user, new SignerKey(signer));
            All = [_key];
            return;
        }

        var secret = signIn.Password?.Value ?? string.Empty;
        _password = new PasswordAuthenticationMethod(user, secret);
        _questions = new KeyboardInteractiveAuthenticationMethod(user);
        _questions.AuthenticationPrompt += (_, e) => Answer(e, secret);
        All = [_password, _questions];
    }

    internal AuthenticationMethod[] All { get; }

    /// <summary>Gets why a refused sign-in was refused. SSH.NET fills 'AllowedAuthentications' of a method only after the computer turned that method down.</summary>
    internal SshOpenFailureKind Refused =>
        _password is null ? SshOpenFailureKind.KeyRejected
        : _asked || _password.AllowedAuthentications is { Length: > 0 } ? SshOpenFailureKind.WrongPassword
        : SshOpenFailureKind.PasswordsNotAllowed;

    public void Dispose()
    {
        _key?.Dispose();
        _password?.Dispose();
        _questions?.Dispose();
    }

    // Only a question that hides the answer gets the password. A question whose answer is shown asks for something else, such as a one-time code.
    private void Answer(AuthenticationPromptEventArgs asked, string secret)
    {
        foreach (var prompt in asked.Prompts)
        {
            _asked |= !prompt.IsEchoed;
            prompt.Response = prompt.IsEchoed ? string.Empty : secret;
        }
    }
}
