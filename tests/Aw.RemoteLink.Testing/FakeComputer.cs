using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Testing;

/// <summary>The computer behind the fakes: its Sindri, its sshd and its 'authorized_keys'. Tests set what they need before a call.</summary>
public sealed class FakeComputer
{
    /// <summary>The install id a Sindri on this computer names.</summary>
    public static readonly InstallId FirstInstall = InstallId.Create("0123456789abcdef0123456789abcdef").Value;

    /// <summary>Another install id, for a computer that changed.</summary>
    public static readonly InstallId OtherInstall = InstallId.Create("fedcba9876543210fedcba9876543210").Value;

    /// <summary>A port where nothing listens: an open there is refused.</summary>
    public const int ClosedPort = 1;

    /// <summary>Gets or sets the host key sshd shows.</summary>
    public HostKeyOffer HostKey { get; set; } = new("ssh-ed25519", "SHA256hostkeyfingerprintFIRSTxxxxxxxxxxxxxxxxx", 256);

    /// <summary>Gets or sets a value indicating whether the network reaches the computer.</summary>
    public bool Reachable { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether sshd takes passwords.</summary>
    public bool PasswordsAllowed { get; set; } = true;

    /// <summary>Gets or sets the password sshd accepts.</summary>
    public string Password { get; set; } = "correct-horse-battery";

    /// <summary>Gets or sets the 'authorized_keys' text; null means no file.</summary>
    public string? AuthorizedKeys { get; set; }

    /// <summary>Gets or sets a value indicating whether the 'sindri' command exists.</summary>
    public bool SindriInstalled { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether Sindri runs.</summary>
    public bool SindriRunning { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether remote access is on.</summary>
    public bool RemoteEnabled { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the remote port is open while remote access is on.</summary>
    public bool Listening { get; set; } = true;

    /// <summary>Gets or sets how many status reads still find the remote port closed, as right after a start.</summary>
    public int ReadsBeforeListening { get; set; }

    /// <summary>Gets or sets what the start command prints when it fails at once; null means it works.</summary>
    public string? StartError { get; set; }

    /// <summary>Gets or sets the reason the status gives when remote access is on and the port is not open; null gives none.</summary>
    public string? ClosedReason { get; set; }

    /// <summary>Gets or sets a value indicating whether the closed remote port is still opening, as right after a start.</summary>
    public bool PortOpening { get; set; }

    /// <summary>Gets or sets a value indicating whether the pair command finds the remote port closed after 'status' found it open.</summary>
    public bool PairFindsPortClosed { get; set; }

    /// <summary>Gets or sets a value indicating whether the pair command finds the remote port still opening.</summary>
    public bool PairFindsPortOpening { get; set; }

    /// <summary>Gets or sets a value indicating whether the status names an install id.</summary>
    public bool NamesInstall { get; set; } = true;

    /// <summary>Gets or sets the remote port Sindri listens on.</summary>
    public int RemotePort { get; set; } = 7411;

    /// <summary>Gets or sets the install id the status names.</summary>
    public InstallId Install { get; set; } = FirstInstall;

    /// <summary>Gets or sets the install id that answers behind the forward; null means the status's own.</summary>
    public InstallId? Served { get; set; }

    /// <summary>Gets or sets a value indicating whether something that is not a Sindri answers behind the forward.</summary>
    public bool ServesSomethingElse { get; set; }

    /// <summary>Gets or sets a value indicating whether sshd refuses to open the forward.</summary>
    public bool RefuseForward { get; set; }

    /// <summary>Gets or sets the pair code the next pair command prints.</summary>
    public string PairCode { get; set; } = "ABCDE-FGHJK-MNPQR-STVWX-YZ0123";

    /// <summary>Gets the pair commands that ran.</summary>
    public int PairsMinted { get; internal set; }

    /// <summary>Makes the answer of the status command.</summary>
    /// <returns>The run.</returns>
    public SshRun StatusRun()
    {
        if (!SindriInstalled)
        {
            return new SshRun(127, string.Empty, "sh: sindri: not found");
        }

        if (!SindriRunning)
        {
            return new SshRun(1, "{\"enabled\":null,\"running\":false,\"listening\":false,\"remotePort\":null,\"installId\":null,\"version\":null,\"devices\":[]}", string.Empty);
        }

        var install = NamesInstall ? $"\"{Install}\"" : "null";
        var enabled = RemoteEnabled ? "true" : "false";
        var listening = PortOpen() ? "true" : "false";
        var closed = ClosedReason is null ? "null" : $"\"{ClosedReason}\"";
        var port = RemoteEnabled ? RemotePort.ToString(System.Globalization.CultureInfo.InvariantCulture) : "null";
        var code = ClosedCodeField(listening);
        return new SshRun(
            0,
            $"Welcome to the laptop\n{{\"enabled\":{enabled},\"running\":true,\"listening\":{listening},\"closedReason\":{closed}{code},\"remotePort\":{port},\"installId\":{install},\"version\":\"0.1\",\"devices\":[]}}",
            string.Empty);
    }

    private string ClosedCodeField(string listening) =>
        PortOpening && RemoteEnabled && listening == "false" ? ",\"closedCode\":\"SND-REMOTE-024\"" : string.Empty;

    private bool PortOpen() => ReadsBeforeListening-- <= 0 && RemoteEnabled && Listening;

    /// <summary>Makes the answer of the pair command.</summary>
    /// <returns>The run.</returns>
    public SshRun PairRun()
    {
        if (!SindriInstalled)
        {
            return new SshRun(127, string.Empty, "sh: sindri: not found");
        }

        if (!RemoteEnabled || !SindriRunning)
        {
            return new SshRun(2, string.Empty, "SND-REMOTE-004: remote access is off");
        }

        if (PairFindsPortClosed)
        {
            return new SshRun(2, string.Empty, "SND-REMOTE-004: the remote port is closed, so no pair code is made");
        }

        if (PairFindsPortOpening)
        {
            return new SshRun(2, string.Empty, "SND-REMOTE-024: the remote port is still opening");
        }

        PairsMinted++;
        return new SshRun(0, $"{{\"code\":\"{PairCode}\",\"expiresAt\":\"2026-12-18T22:00:00Z\",\"tunnel\":\"x\",\"url\":\"y\"}}", string.Empty);
    }
}
