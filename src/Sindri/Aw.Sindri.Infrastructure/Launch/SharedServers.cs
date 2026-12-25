namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// The programs a session may have started that others still use, so ending the session leaves them and what they started:
/// the C# compiler server, a reusable or server MSBuild node, the Razor server and 'sindri serve'. Matching only ever ends less.
/// </summary>
internal static class SharedServers
{
    internal static bool Is(string commandLine)
    {
        ArgumentNullException.ThrowIfNull(commandLine);
        var words = commandLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return CompilerServer(words) || MSBuildNode(words) || RazorServer(words) || SindriServe(words);
    }

    // why: the program and its pipe argument, not the name alone: an agent's prompt may mention the server
    private static bool CompilerServer(string[] words) =>
        words.Any(static word => Program(word, "VBCSCompiler")) && words.Any(static word => word.StartsWith("-pipename:", StringComparison.OrdinalIgnoreCase));

    private static bool MSBuildNode(string[] words) =>
        words.Any(static word => Switch(word, "nodemode:8"))
        || (words.Any(static word => SwitchStart(word, "nodemode:")) && words.Any(static word => Switch(word, "nodeReuse:true") || Switch(word, "nr:true")));

    private static bool RazorServer(string[] words) =>
        words.Any(static word => Program(word, "rzc")) && words.Contains("server", StringComparer.Ordinal);

    private static bool SindriServe(string[] words) =>
        words.Zip(words.Skip(1)).Any(static pair => Program(pair.First, "sindri") && string.Equals(pair.Second, "serve", StringComparison.Ordinal));

    private static bool Program(string word, string name)
    {
        var file = word[(word.LastIndexOf('/') + 1)..];
        return string.Equals(file, name, StringComparison.Ordinal) || string.Equals(file, name + ".dll", StringComparison.Ordinal);
    }

    private static bool Switch(string word, string name) =>
        word[0] is '/' or '-' && word.AsSpan(1).Equals(name, StringComparison.OrdinalIgnoreCase);

    private static bool SwitchStart(string word, string name) =>
        word[0] is '/' or '-' && word.AsSpan(1).StartsWith(name, StringComparison.OrdinalIgnoreCase);
}
