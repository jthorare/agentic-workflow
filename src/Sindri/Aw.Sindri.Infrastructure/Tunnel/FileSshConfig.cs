using System.IO.Enumeration;
using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Infrastructure.Tunnel;

/// <summary>The ssh config on disk, with its Include files (ssh_config(5): relative paths start in ~/.ssh, '~' is the home, the last segment may be a glob).</summary>
internal sealed class FileSshConfig(TunnelSettings settings) : ISshConfigSource
{
    private const int Deepest = 8;

    /// <inheritdoc />
    public IReadOnlyList<string> Aliases()
    {
        var (aliases, seen) = (new List<string>(), new HashSet<string>(StringComparer.Ordinal));
        Read(settings.ConfigPath, depth: 0, aliases, seen);
        return [.. aliases.Distinct(StringComparer.Ordinal)];
    }

    private void Read(string path, int depth, List<string> aliases, HashSet<string> seen)
    {
        if (depth > Deepest || !seen.Add(path))
        {
            return;
        }

        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return;   // no config, or one this user can't read: no suggestions from it
        }

        var scan = SshConfigScan.Of(text);
        aliases.AddRange(scan.Aliases);
        foreach (var file in scan.Includes.SelectMany(Expand))
        {
            Read(file, depth + 1, aliases, seen);
        }
    }

    private IEnumerable<string> Expand(string include)
    {
        var home = Path.GetDirectoryName(settings.UserSshDirectory) ?? settings.UserSshDirectory;
        var path = include.StartsWith("~/", StringComparison.Ordinal) ? Path.Combine(home, include[2..]) : Path.Combine(settings.UserSshDirectory, include);
        var (folder, pattern) = (Path.GetDirectoryName(path), Path.GetFileName(path));
        if (folder is null || pattern.Length == 0 || folder.IndexOfAny(['*', '?']) >= 0)
        {
            return [];
        }

        try
        {
            return [.. Directory.EnumerateFiles(folder).Where(f => FileSystemName.MatchesSimpleExpression(pattern, Path.GetFileName(f), ignoreCase: false)).Order(StringComparer.Ordinal)];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
