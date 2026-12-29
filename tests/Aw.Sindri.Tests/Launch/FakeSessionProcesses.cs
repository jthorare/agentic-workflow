using Aw.Sindri.Infrastructure.Launch;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Launch;

/// <summary>A made-up process table. A signal ends nothing unless <see cref="EndsOnSignal"/> is set.</summary>
internal sealed class FakeSessionProcesses(IReadOnlyList<SessionProcess> rows, TimeProvider? clock = null) : ISessionProcesses
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public IReadOnlyList<SessionProcess>? Rows { get; set; } = rows;

    public SessionProcess? Now { get; set; }

    public bool EndsOnSignal { get; set; }

    public int? IgnoresSignal { get; set; }

    public TimeSpan ReadDuration { get; set; }

    public Action? OnRead { get; set; }

    public IList<(int Pid, int Signal, DateTimeOffset At)> Sent { get; } = [];

    public IEnumerable<int> Signalled => Sent.Select(static sent => sent.Pid).Distinct().Order();

    /// <summary>What each process runs; a null entry is a command line that can't be read.</summary>
    public IDictionary<int, string?> Commands { get; } = new Dictionary<int, string?>();

    public IReadOnlyList<SessionProcess>? Table(CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return null;
        }

        if (ReadDuration > TimeSpan.Zero && _clock is FakeTimeProvider fake)
        {
            fake.Advance(ReadDuration);
            if (cancellationToken.IsCancellationRequested)
            {
                return null;
            }
        }

        OnRead?.Invoke();
        return Rows;
    }

    public SessionProcess? One(int pid, CancellationToken cancellationToken) =>
        cancellationToken.IsCancellationRequested ? null : Now ?? Rows?.Where(row => row.Pid == pid).Cast<SessionProcess?>().FirstOrDefault();

    public string? CommandLine(int pid, CancellationToken cancellationToken) =>
        cancellationToken.IsCancellationRequested ? null : Commands.TryGetValue(pid, out var line) ? line : "made-up";

    /// <summary>The processes that were started with the launch id asked for.</summary>
    public ISet<int> Started { get; } = new HashSet<int>();

    public bool EnvironmentsReadable { get; set; } = true;

    public Action? OnEnvironments { get; set; }

    public IReadOnlySet<int>? StartedWith(string name, string value, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return null;
        }

        OnEnvironments?.Invoke();
        return EnvironmentsReadable && !cancellationToken.IsCancellationRequested ? Started.ToHashSet() : null;
    }

    public void Signal(int pid, int signal)
    {
        Sent.Add((pid, signal, _clock.GetUtcNow()));
        if (EndsOnSignal && signal != IgnoresSignal)
        {
            Rows = [.. (Rows ?? []).Where(row => row.Pid != pid)];
        }
    }
}
