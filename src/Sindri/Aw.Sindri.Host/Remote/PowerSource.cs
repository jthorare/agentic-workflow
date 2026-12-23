namespace Aw.Sindri.Host.Remote;

/// <summary>Whether this computer runs on mains power, read from what each system says. A computer with no battery is on power.</summary>
internal static class PowerSource
{
    /// <summary>Where Linux lists its power supplies, one folder each.</summary>
    internal const string LinuxSupplies = "/sys/class/power_supply";

    /// <summary>Reads the answer of 'pmset -g batt', whose first line is "Now drawing from 'AC Power'" or "... 'Battery Power'".</summary>
    /// <param name="answer">The tool's standard output.</param>
    /// <returns>True on mains power; false on battery and for an answer it doesn't know.</returns>
    internal static bool FromPmset(string answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        return answer.Contains("'AC Power'", StringComparison.Ordinal);
    }

    /// <summary>Reads Linux's power supplies. A battery of a mouse or a headset has the scope 'Device' and doesn't count.</summary>
    /// <param name="folder">The folder that holds one folder per supply.</param>
    /// <returns>True when a mains supply is online, or when the computer has no battery of its own.</returns>
    internal static bool FromLinux(string folder)
    {
        var battery = false;
        foreach (var supply in Supplies(folder))
        {
            var type = Text(supply, "type");
            if ((string.Equals(type, "Mains", StringComparison.Ordinal) || string.Equals(type, "USB", StringComparison.Ordinal)) && string.Equals(Text(supply, "online"), "1", StringComparison.Ordinal))
            {
                return true;
            }

            battery |= string.Equals(type, "Battery", StringComparison.Ordinal) && !string.Equals(Text(supply, "scope"), "Device", StringComparison.Ordinal);
        }

        return !battery;
    }

    private static string[] Supplies(string folder)
    {
        try
        {
            return Directory.Exists(folder) ? Directory.GetDirectories(folder) : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];   // a supply that disappears while it is listed
        }
    }

    private static string? Text(string supply, string name)
    {
        try
        {
            return File.ReadAllText(Path.Combine(supply, name)).Trim();
        }
        catch (IOException)
        {
            return null;   // not every supply has every file
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }
}
