namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// The programs a session may have started that others still use, so ending the session leaves them and what they started:
/// the C# compiler server, a reusable or server MSBuild node, the Razor server and 'sindri serve'. Matching only ever ends less.
/// </summary>
internal static class SharedServers
{
    private static readonly string[] _sindri = ["sindri", "sindri-server"];

    internal static bool Is(string commandLine)
    {
        ArgumentNullException.ThrowIfNull(commandLine);
        var words = commandLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var at = ProgramAt(words);
        if (at < 0)
        {
            return false;
        }

        return Others(Named(words[at]), words[(at + 1)..]);
    }

    private static bool Others(string program, string[] arguments)
    {
        if (string.Equals(program, "MSBuild", StringComparison.Ordinal))
        {
            return ServerNode(arguments);
        }

        if (string.Equals(program, "rzc", StringComparison.Ordinal))
        {
            return arguments.Contains("server", StringComparer.Ordinal);
        }

        return string.Equals(program, "VBCSCompiler", StringComparison.Ordinal)
            || (_sindri.Contains(program, StringComparer.Ordinal) && arguments.Length > 0 && string.Equals(arguments[0], "serve", StringComparison.Ordinal));
    }

    // why: the program that runs, never a word further on: a prompt or a shell's command text may name a server.
    // It is the first word, or for 'dotnet' the first assembly after it.
    private static int ProgramAt(string[] words)
    {
        if (words.Length == 0)
        {
            return -1;
        }

        return string.Equals(Named(words[0]), "dotnet", StringComparison.Ordinal)
            ? Array.FindIndex(words, static word => word.EndsWith(".dll", StringComparison.Ordinal))
            : 0;
    }

    internal static string Named(string word)
    {
        var file = word[(word.LastIndexOf('/') + 1)..];
        return file.EndsWith(".dll", StringComparison.Ordinal) ? file[..^".dll".Length] : file;
    }

    // why: a node mode says it is a helper: a build run with node reuse on is not one
    private static bool ServerNode(string[] arguments) =>
        arguments.Any(static word => Switch(word, "nodemode:8"))
        || (arguments.Any(static word => SwitchStart(word, "nodemode:")) && arguments.Any(static word => Switch(word, "nodeReuse:true") || Switch(word, "nr:true")));

    private static bool Switch(string word, string name) =>
        word[0] is '/' or '-' && word.AsSpan(1).Equals(name, StringComparison.OrdinalIgnoreCase);

    private static bool SwitchStart(string word, string name) =>
        word[0] is '/' or '-' && word.AsSpan(1).StartsWith(name, StringComparison.OrdinalIgnoreCase);
}
