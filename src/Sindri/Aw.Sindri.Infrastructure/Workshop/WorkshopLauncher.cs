using System.ComponentModel;
using System.Diagnostics;
using Aw.Sindri.Core.Workshop;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>Starts a step's program in a session of its own, with only the variables it is given.</summary>
internal static class WorkshopLauncher
{
    private const string Perl = "/usr/bin/perl";

    // why: the block form of exec never hands a single word to a shell
    private const string OwnSession = "POSIX::setsid() == -1 and die \"setsid: $!\\n\"; exec { $ARGV[0] } @ARGV or die \"Sindri can't start $ARGV[0]: $!\\n\"";

    /// <summary>Starts the program.</summary>
    /// <param name="words">The program and its arguments, with the ports filled in.</param>
    /// <param name="folder">The folder it runs in.</param>
    /// <param name="variables">All its variables.</param>
    /// <returns>The process, or why it didn't start.</returns>
    internal static (Process? Process, string? Problem) Start(IReadOnlyList<string> words, string folder, IReadOnlyDictionary<string, string> variables)
    {
        if (!Directory.Exists(folder))
        {
            return (null, "its folder doesn't exist");
        }

        var start = ChildEnvironment.Start(Perl, ["-MPOSIX", "-e", OwnSession, "--", .. words]);
        start.WorkingDirectory = folder;
        start.RedirectStandardInput = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        start.Environment.Clear();
        foreach (var (name, value) in variables)
        {
            start.Environment[name] = value;
        }

        try
        {
            return Process.Start(start) is { } process ? (process, null) : (null, "the system didn't start it");
        }
        catch (Win32Exception e)
        {
            return (null, $"{Perl} didn't start: {e.Message}");
        }
    }

    /// <summary>The folder a step runs in. Its place is looked up now, not when the plan was read.</summary>
    /// <param name="root">The worktree, with links resolved.</param>
    /// <param name="step">The step.</param>
    /// <returns>The folder, or null when it leads out of the repo.</returns>
    internal static string? Folder(string root, WorkshopStep step) => step.Dir is null ? root : WorkshopPlace.Of(root, step.Dir);
}
