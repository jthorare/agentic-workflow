using System.Globalization;

namespace Aw.Sindri.Core.Tunnel;

/// <summary>What 'ssh -G' says a host resolves to. Shown to the person, so they see which machine an alias means.</summary>
/// <param name="HostName">The real host name or address.</param>
/// <param name="User">The login.</param>
/// <param name="Port">The ssh port.</param>
public sealed record SshResolved(string HostName, string User, int Port)
{
    /// <summary>Reads 'ssh -G' output: one lower-case keyword and its value per line.</summary>
    /// <param name="output">The output.</param>
    /// <returns>The resolved host, or null when the output names no host.</returns>
    public static SshResolved? Parse(string output)
    {
        ArgumentNullException.ThrowIfNull(output);
        var (name, user, port) = ((string?)null, string.Empty, 22);
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var space = line.IndexOf(' ', StringComparison.Ordinal);
            if (space <= 0)
            {
                continue;
            }

            var value = line[(space + 1)..].Trim();
            switch (line[..space])
            {
                case "hostname":
                    name = value;
                    break;
                case "user":
                    user = value;
                    break;
                case "port" when int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number):
                    port = number;
                    break;
                default:
                    break;
            }
        }

        return name is { Length: > 0 } ? new SshResolved(name, user, port) : null;
    }
}
