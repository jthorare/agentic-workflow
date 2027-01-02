using System.Globalization;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Add computer, its password asked again, and Edit. The password isn't kept here: the field reads and writes the session's <see cref="OneTimePassword"/>.</summary>
internal sealed class ComputerFormViewModel : ObservableObject
{
    private readonly ComputerId _id;
    private readonly OneTimePassword _password;
    private string _name;
    private string _host;
    private string _user;
    private string _port;

    /// <summary>The form.</summary>
    /// <param name="mode">What it is open for.</param>
    /// <param name="start">What the fields start with.</param>
    /// <param name="password">Where the password goes.</param>
    /// <param name="actions">What its buttons do.</param>
    internal ComputerFormViewModel(FormMode mode, Computer start, OneTimePassword password, FormActions actions)
    {
        (Mode, _id, _password) = (mode, start.Id, password);
        (_name, _host, _user, _port) = (start.Name, start.Host, start.User, start.Port.ToString(CultureInfo.InvariantCulture));
        password.Listener = () => OnChanged(nameof(Password));
        Submit = new PhoneCommand(() => Check(needsPassword: AsksPassword) is { } computer
            ? (UsesKey ? actions.UseKey(computer) : actions.Submit(computer))
            : Task.CompletedTask);
        PickPassword = new PhoneCommand(() => UsesKey = false);
        PickKey = new PhoneCommand(() =>
        {
            // why: a password that will not be used is not kept
            _password.Clear();
            UsesKey = true;
        });
        Remove = new PhoneCommand(actions.Remove);
        Cancel = new PhoneCommand(actions.Cancel);
    }

    /// <summary>Gets what the form is open for.</summary>
    public FormMode Mode { get; }

    /// <summary>Gets the screen's title.</summary>
    public string Title => Mode switch
    {
        FormMode.Edit => PhoneLabels.EditComputer,
        FormMode.Password => PhoneLabels.EnterPassword,
        FormMode.Add => PhoneLabels.AddComputer,
        _ => PhoneLabels.AddComputer,
    };

    /// <summary>Gets the main button's words.</summary>
    public string SubmitLabel => Mode switch
    {
        _ when UsesKey => PhoneLabels.ShowKey,
        FormMode.Edit => PhoneLabels.Save,
        FormMode.Password => PhoneLabels.Connect,
        FormMode.Add => PhoneLabels.AddComputer,
        _ => PhoneLabels.AddComputer,
    };

    /// <summary>Gets a value indicating whether the form asks for the password.</summary>
    public bool AsksPassword => SignsIn && !UsesKey;

    /// <summary>Gets a value indicating whether the form signs in, and so offers the two ways to.</summary>
    public bool SignsIn => Mode != FormMode.Edit;

    /// <summary>Gets a value indicating whether the phone's key is to sign in, and no password.</summary>
    public bool UsesKey
    {
        get;
        private set
        {
            Set(ref field, value);
            Problem = null;
            OnChanged(nameof(AsksPassword));
            OnChanged(nameof(SubmitLabel));
            OnChanged(nameof(PasswordSpoken));
            OnChanged(nameof(KeySpoken));
        }
    }

    /// <summary>Gets what a screen reader says for the password's half of the choice.</summary>
    public string PasswordSpoken => Spoken(PhoneLabels.WithPassword, !UsesKey);

    /// <summary>Gets what a screen reader says for the key's half of the choice.</summary>
    public string KeySpoken => Spoken(PhoneLabels.WithKey, UsesKey);

    /// <summary>Gets a value indicating whether the form can remove the computer.</summary>
    public bool CanRemove => Mode == FormMode.Edit;

    /// <summary>Gets or sets the name.</summary>
    public string Name
    {
        get => _name;
        set => Set(ref _name, value ?? string.Empty);
    }

    /// <summary>Gets or sets the host as typed. A pasted ssh address fills the user and the port; the text stays.</summary>
    public string Host
    {
        get => _host;
        set
        {
            Set(ref _host, value ?? string.Empty);
            if (HostText.Read(_host) is { } parts)
            {
                User = parts.User ?? User;
                Port = parts.Port?.ToString(CultureInfo.InvariantCulture) ?? Port;
            }

            OnChanged(nameof(HostNote));
        }
    }

    /// <summary>Gets what the form took from a pasted address, or null.</summary>
    public string? HostNote => HostText.Read(_host) is { } parts ? PhoneLabels.Filled(parts) : null;

    /// <summary>Gets or sets the login name.</summary>
    public string User
    {
        get => _user;
        set => Set(ref _user, value ?? string.Empty);
    }

    /// <summary>Gets or sets the port as typed.</summary>
    public string Port
    {
        get => _port;
        set => Set(ref _port, value ?? string.Empty);
    }

    /// <summary>Gets or sets the password's text.</summary>
    public string Password
    {
        get => _password.Text;
        set => _password.Text = value ?? string.Empty;
    }

    /// <summary>Gets what is wrong with what was typed, or null. It never repeats it.</summary>
    public string? Problem
    {
        get;
        private set => Set(ref field, value);
    }

    /// <summary>Gets what the main button does.</summary>
    public PhoneCommand Submit { get; }

    /// <summary>Gets what the password's half of the choice does.</summary>
    public PhoneCommand PickPassword { get; }

    /// <summary>Gets what the key's half of the choice does. It sends nothing: the main button shows the key.</summary>
    public PhoneCommand PickKey { get; }

    /// <summary>Gets what Remove computer does.</summary>
    public PhoneCommand Remove { get; }

    /// <summary>Gets what Cancel does.</summary>
    public PhoneCommand Cancel { get; }

    private static string Spoken(string way, bool chosen) => "Sign in with: " + way + (chosen ? ", chosen" : string.Empty);

    // The computer the fields name, or null with the first problem said.
    private Computer? Check(bool needsPassword)
    {
        var computer = new Computer(_id, Name.Trim(), HostText.Read(Host)?.Host ?? Host.Trim(), User.Trim(), HostText.Port(Port.Trim()) ?? 0);
        Problem = Wrong(computer) ?? (needsPassword && !_password.IsSet ? PhoneLabels.PasswordMissing : null);
        return Problem is null ? computer : null;
    }

    private static string? Wrong(Computer computer) => computer switch
    {
        _ when computer.Name.Length == 0 => PhoneLabels.NameMissing,
        _ when !HostText.IsHost(computer.Host) || (computer with { Name = "a", User = "a", Port = 1 }).Check().IsError => PhoneLabels.HostInvalid,
        _ when (computer with { Name = "a", Port = 1 }).Check().IsError => PhoneLabels.UserInvalid,
        { Port: 0 } => PhoneLabels.PortInvalid,
        _ when computer.Check().IsError => PhoneLabels.NameInvalid,
        _ => null,
    };
}
