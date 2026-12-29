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
        Submit = new PhoneCommand(() => Check(needsPassword: mode != FormMode.Edit) is { } computer ? actions.Submit(computer) : Task.CompletedTask);
        UseKey = new PhoneCommand(() => Check(needsPassword: false) is { } computer ? actions.UseKey(computer) : Task.CompletedTask);
        Remove = new PhoneCommand(actions.Remove);
        Cancel = new PhoneCommand(actions.Cancel);
    }

    /// <summary>Gets what speaks the problem of a press: the same words again change nothing on the screen.</summary>
    internal Action<string> Say { get; init; } = static _ => { };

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
        FormMode.Edit => PhoneLabels.Save,
        FormMode.Password => PhoneLabels.Connect,
        FormMode.Add => PhoneLabels.AddComputer,
        _ => PhoneLabels.AddComputer,
    };

    /// <summary>Gets a value indicating whether the form asks for the password.</summary>
    public bool AsksPassword => Mode != FormMode.Edit;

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

    /// <summary>Gets what a tapped notification says while this page is up, else empty.</summary>
    public string TapLine
    {
        get;
        internal set
        {
            Set(ref field, value);
            OnChanged(nameof(HasTapLine));
        }
    } = string.Empty;

    /// <summary>Gets a value indicating whether there is such a line.</summary>
    public bool HasTapLine => TapLine.Length > 0;

    /// <summary>Gets what is wrong with what was typed, or null. It never repeats it.</summary>
    public string? Problem
    {
        get;
        private set => Set(ref field, value);
    }

    /// <summary>Gets what the main button does.</summary>
    public PhoneCommand Submit { get; }

    /// <summary>Gets what 'use a key' does.</summary>
    public PhoneCommand UseKey { get; }

    /// <summary>Gets what Remove computer does.</summary>
    public PhoneCommand Remove { get; }

    /// <summary>Gets what Cancel does.</summary>
    public PhoneCommand Cancel { get; }

    // The computer the fields name, or null with the first problem said.
    private Computer? Check(bool needsPassword)
    {
        var computer = new Computer(_id, Name.Trim(), HostText.Read(Host)?.Host ?? Host.Trim(), User.Trim(), HostText.Port(Port.Trim()) ?? 0);
        Problem = Wrong(computer) ?? (needsPassword && !_password.IsSet ? PhoneLabels.PasswordMissing : null);
        if (Problem is null)
        {
            return computer;
        }

        Say(Problem);
        return null;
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
