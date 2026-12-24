using System.Diagnostics;
using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Control;

/// <summary>
/// Starts '&lt;this binary&gt; serve' through /bin/sh with exec, so the pid is the control plane's, stdin is /dev/null and
/// its output is appended to &lt;home&gt;/logs/serve.log (0600, under umask 077): the child keeps no pipe of the terminal
/// that started it. It runs in its own session (perl's POSIX::setsid before the exec), so a Ctrl-C during the start wait
/// or a kill of the starting terminal's process group doesn't reach it. A failed setsid or exec stops the start: perl writes
/// 'SND-CLI-002 setsid: &lt;reason&gt;' or 'SND-CLI-002 exec &lt;path&gt;: &lt;reason&gt;' to the log, so the start reports why.
/// Without /usr/bin/perl it is a plain exec, after one log line that doesn't start with 'SND-' saying serve is not detached.
/// On macOS the children of a background process stay in the background class, so the same perl lifts serve out of it:
/// setpriority ends the class that 'taskpolicy -b' gives, and 'taskpolicy -a' (same pid) ends the one of a launchd
/// 'ProcessType=Background' job. Neither ends a background QoS clamp (<see cref="InBackground"/> reports that one).
/// taskpolicy goes in front only when it and the executable can be executed; a spawn it then fails writes 'taskpolicy: posix_spawn: ...'.
/// The log is appended to across runs, so the child's error line is looked for only past the length the log had before it
/// started: an earlier run's 'SND-LEASE-001' isn't this child's.
/// </summary>
internal sealed class ServeLauncher : IControlPlaneLauncher
{
    private const string Perl = "/usr/bin/perl";
    private const string TaskPolicy = "/usr/sbin/taskpolicy";
    private const int BackgroundPriority = 4;   // macOS holds its background class at 4 or below; a normal process has 31
    private readonly SindriSettings _settings;
    private readonly string? _executable;
    private readonly IReadOnlyList<string> _parent;
    private readonly string _taskPolicy;

    /// <summary>The launcher of this binary's own 'serve'.</summary>
    /// <param name="settings">Where the logs go.</param>
    public ServeLauncher(SindriSettings settings)
        : this(settings, Environment.ProcessPath)
    {
    }

    /// <summary>The launcher of <paramref name="executable"/>'s 'serve' (a stub in the contract tests).</summary>
    /// <param name="settings">Where the logs go.</param>
    /// <param name="executable">The executable, or null when unknown.</param>
    /// <param name="parent">The command that starts the shell, so a test can start it from a background parent.</param>
    /// <param name="taskPolicy">The program that gives serve the app policy, so a test can name one that isn't there.</param>
    internal ServeLauncher(SindriSettings settings, string? executable, IReadOnlyList<string>? parent = null, string taskPolicy = TaskPolicy)
    {
        _taskPolicy = taskPolicy;
        _settings = settings;
        _executable = executable;
        _parent = parent ?? [];
    }

    public Result<ILaunchedProcess> Launch()
    {
        var logs = Path.Combine(_settings.Home, "logs");
        OwnerOnly.EnsureDirectory(_settings.Home);
        OwnerOnly.EnsureDirectory(logs);
        var log = Path.Combine(logs, "serve.log");
        var self = _executable;
        if (self is null)
        {
            return SindriErrors.StartFailed.With("this process's executable path is unknown, so 'sindri serve' can't be started");
        }

        var start = File.Exists(log) ? new FileInfo(log).Length : 0;
        var lift = OperatingSystem.IsMacOS() ? $"setpriority(4, 0, 0); unshift @ARGV, \"{_taskPolicy}\", \"-a\" if -x $ARGV[0] && -x \"{_taskPolicy}\"; " : string.Empty;
        var detach = File.Exists(Perl)
            ? $"exec {Perl} -MPOSIX -e 'POSIX::setsid() == -1 and die \"SND-CLI-002 setsid: $!\\n\"; {lift}exec @ARGV or die \"SND-CLI-002 exec $ARGV[0]: $!\\n\"'"
            : "echo \"sindri: /usr/bin/perl not found, so serve runs in this terminal's session (not detached)\" >>\"$1\"; exec";
        string[] command = [.. _parent, "/bin/sh", "-c", $"umask 077; {detach} \"$0\" serve </dev/null >>\"$1\" 2>&1", self, log];
        var process = Process.Start(ChildEnvironment.Start(command[0], command[1..]));
        if (process is null)
        {
            return SindriErrors.StartFailed.With("/bin/sh didn't start");
        }

        OwnerOnly.RestrictFiles(log);   // a log left from before, with wider permissions
        return new Launched(process, log, start);
    }

    public ValueTask<bool> InBackground(int pid, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsMacOS())
        {
            return ValueTask.FromResult(false);
        }

        var run = new ProcessToolRunner().Run("/bin/ps", ["-o", "pri=", "-p", pid.ToString(CultureInfo.InvariantCulture)], TimeSpan.FromSeconds(10), cancellationToken: cancellationToken);
        return ValueTask.FromResult(run is { Outcome: ToolOutcome.Exited, ExitCode: 0 }
            && int.TryParse(run.Output.AsSpan().Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var priority)
            && priority <= BackgroundPriority);
    }

    private sealed class Launched(Process process, string log, long start) : ILaunchedProcess
    {
        public int Pid => process.Id;

        public string LogPath => log;

        public bool HasExited => process.HasExited;

        public string LastError() => File.Exists(log)
            ? OwnLines().LastOrDefault(IsErrorLine) ?? "no error line in the log"
            : "no log";

        // why: taskpolicy, not perl, execs serve, so a binary it can't spawn (no interpreter, wrong architecture) is reported in its words
        private static bool IsErrorLine(string line) =>
            line.StartsWith("SND-", StringComparison.Ordinal) || line.StartsWith("taskpolicy: posix_spawn:", StringComparison.Ordinal);

        /// <summary>The lines this child appended (all of them when the log was cut shorter than it was at the start).</summary>
        private IEnumerable<string> OwnLines()
        {
            using var stream = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            _ = stream.Seek(stream.Length >= start ? start : 0, SeekOrigin.Begin);
            using var reader = new StreamReader(stream);
            while (reader.ReadLine() is { } line)
            {
                yield return line;
            }
        }

        public void Dispose() => process.Dispose();
    }
}
