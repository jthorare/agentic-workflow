namespace Aw.Sindri.Cli.Delegation;

/// <summary>Whether the .NET runtime that 'sindri-server' needs can be found, looked up where its own starter looks: DOTNET_ROOT, then the installed locations.</summary>
internal static class DotnetRuntime
{
    private static readonly string[] _defaults = OperatingSystem.IsMacOS()
        ? ["/usr/local/share/dotnet"]
        : ["/usr/share/dotnet", "/usr/lib/dotnet", "/usr/lib64/dotnet"];
    private static readonly string[] _registered = ["/etc/dotnet/install_location", $"/etc/dotnet/install_location_{Architecture}"];

    private static readonly string[] _variables = [$"DOTNET_ROOT_{Architecture.ToUpperInvariant()}", "DOTNET_ROOT"];

    private static string Architecture => System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();

    /// <summary>What is wrong with the runtime of <paramref name="server"/>.</summary>
    /// <param name="server">The server's path.</param>
    /// <param name="environment">Reads an environment variable.</param>
    /// <returns>The problem, or null when a runtime is there or the server brings its own.</returns>
    internal static string? Problem(string server, Func<string, string?> environment)
    {
        if (!File.Exists(server + ".runtimeconfig.json"))
        {
            return null;   // not a framework-dependent build
        }

        foreach (var variable in _variables)
        {
            if (environment(variable) is { Length: > 0 } root)
            {
                return Holds(root) ? null : $"{variable} is {root}, which holds no .NET runtime";
            }
        }

        return _defaults.Concat(_registered.Where(File.Exists).Select(static file => File.ReadAllText(file).Trim())).Any(Holds)
            ? null
            : "no .NET runtime is installed and DOTNET_ROOT isn't set";
    }

    private static bool Holds(string root) => Directory.Exists(Path.Combine(root, "host", "fxr"));
}
