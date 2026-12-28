using Aw.Kernel;

namespace Aw.RemoteLink.Core;

/// <summary>What the person typed for one computer.</summary>
/// <param name="Id">The id of this computer on this phone.</param>
/// <param name="Name">The name the phone shows.</param>
/// <param name="Host">The host name or address ssh connects to.</param>
/// <param name="User">The login name.</param>
/// <param name="Port">The ssh port.</param>
public sealed record Computer(ComputerId Id, string Name, string Host, string User, int Port = 22)
{
    private const int MaxHost = 253;
    private const int MaxUser = 128;
    private const int MaxName = 100;

    /// <summary>Checks what the person typed before anything connects.</summary>
    /// <returns>This computer, or the refusal that names the field.</returns>
    public Result<Computer> Check()
    {
        if (Port is < 1 or > 65535)
        {
            return RemoteLinkErrors.Invalid.With("the port is 1 to 65535");
        }

        if (BadWord(Host, MaxHost))
        {
            return RemoteLinkErrors.Invalid.With("the host is 1 to 253 characters with no space, no control character and no leading '-'");
        }

        if (BadWord(User, MaxUser))
        {
            return RemoteLinkErrors.Invalid.With("the user is 1 to 128 characters with no space, no control character and no leading '-'");
        }

        return string.IsNullOrWhiteSpace(Name) || Name.Length > MaxName || Name.Any(char.IsControl)
            ? RemoteLinkErrors.Invalid.With("the name is 1 to 100 characters with no control character")
            : this;
    }

    private static bool BadWord(string? text, int max) =>
        string.IsNullOrEmpty(text) || text.Length > max || text[0] == '-' || text.Any(static c => char.IsWhiteSpace(c) || char.IsControl(c));
}
