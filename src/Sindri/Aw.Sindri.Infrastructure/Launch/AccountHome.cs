using System.Globalization;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>The home folder of the account this process runs as. HOME doesn't count: a scratch Sindri moves it, and still shares the account's tmux server folder in /tmp (issue 7062).</summary>
internal static class AccountHome
{
    private const string Passwd = "/etc/passwd";

    /// <summary>The folder, or null when the account isn't listed on this computer (a directory service, a container's bare uid).</summary>
    /// <returns>The folder or null.</returns>
    internal static string? Read()
    {
        if (OperatingSystem.IsMacOS())
        {
            var folder = "/Users/" + Environment.UserName;   // from the account, not from USER; macOS lists no people in /etc/passwd
            return Directory.Exists(folder) ? folder : null;
        }

        try
        {
            return OperatingSystem.IsLinux() ? InPasswd(File.ReadLines(Passwd), OwnUid.Read()) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The home folder of <paramref name="uid"/> in the lines of a passwd file ('name:x:uid:gid:gecos:home:shell').</summary>
    /// <param name="lines">The lines.</param>
    /// <param name="uid">The account's number.</param>
    /// <returns>The folder or null.</returns>
    internal static string? InPasswd(IEnumerable<string> lines, int uid)
    {
        var number = uid.ToString(CultureInfo.InvariantCulture);
        var fields = lines.Select(static line => line.Split(':')).FirstOrDefault(f => f.Length > 5 && string.Equals(f[2], number, StringComparison.Ordinal));
        return fields is [_, _, _, _, _, { Length: > 0 } home, ..] ? home : null;
    }
}
