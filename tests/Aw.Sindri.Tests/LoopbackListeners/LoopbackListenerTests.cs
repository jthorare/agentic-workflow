using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using Aw.Kernel.Testing;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.LoopbackListeners;

/// <summary>The loopback HttpListener fakes in Aw.Sindri.Testing start through one helper that takes a fresh port when the first one is taken (#2387).</summary>
[Lane(TestLane.Integration)]
public sealed partial class LoopbackListenerTests
{
    [GeneratedRegex(@"new\s+HttpListener\s*\(|HttpListener\s+\w+\s*=\s*new\s*\(\s*\)", RegexOptions.None, matchTimeoutMilliseconds: 2000)]
    private static partial Regex OwnListener { get; }

    [Fact]
    public void Start_takes_a_fresh_port_when_the_first_one_is_taken()
    {
        using var held = new TcpListener(IPAddress.Loopback, 0);
        held.Start();
        var heldPort = ((IPEndPoint)held.LocalEndpoint).Port;
        var handed = new List<int>();

        // #4570: FreePort releases its port before Start binds it, so a parallel test can take it and Start asks once more. The claim
        // is that the taken port was refused and a later port bound, not how many tries that took.
        var (listener, baseUri) = LoopbackListener.Start(() =>
        {
            var port = handed.Count == 0 ? heldPort : FreePort();
            handed.Add(port);
            return port;
        });
        try
        {
            Assert.True(listener.IsListening);
            Assert.NotEqual(heldPort, baseUri.Port);
            Assert.True(handed.Count >= 2, $"Start asked for {handed.Count} port(s); the held one must be refused first");
            Assert.Equal(heldPort, handed[0]);
            Assert.Equal(handed[^1], baseUri.Port);
        }
        finally
        {
            listener.Close();
        }
    }

    [Fact]
    public void Start_gives_up_after_its_attempts_when_every_port_is_taken()
    {
        using var held = new TcpListener(IPAddress.Loopback, 0);
        held.Start();
        var heldPort = ((IPEndPoint)held.LocalEndpoint).Port;
        var calls = 0;

        _ = Assert.Throws<HttpListenerException>(() =>
        {
            _ = LoopbackListener.Start(() =>
            {
                calls++;
                return heldPort;
            });
        });

        Assert.Equal(LoopbackListener.StartAttempts, calls);
    }

    [Fact]
    public void No_test_fake_builds_its_own_HttpListener()
    {
        var root = RepoRoot();
        var pattern = OwnListener;
        var sep = Path.DirectorySeparatorChar;
        var hits = new List<string>();

        foreach (var project in new[] { "Aw.Sindri.Testing", "Aw.Sindri.Engine.Tests", "Aw.Evidence.Tests" })
        {
            var dir = Path.Combine(root, "tests", project);
            foreach (var file in Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(dir, file);
                if (Path.GetFileName(file) == "LoopbackListener.cs"
                    || relative.StartsWith("bin" + sep, StringComparison.Ordinal)
                    || relative.StartsWith("obj" + sep, StringComparison.Ordinal))
                {
                    continue;
                }

                var lines = File.ReadAllLines(file);
                for (var i = 0; i < lines.Length; i++)
                {
                    if (pattern.IsMatch(lines[i]))
                    {
                        hits.Add(project + sep + relative + ":" + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
                    }
                }
            }
        }

        Assert.True(hits.Count == 0, "These files build their own HttpListener instead of a LoopbackListener.Start: " + string.Join(", ", hits));
    }

    private static int FreePort()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }

    private static string RepoRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "AgenticWorkflow.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("AgenticWorkflow.slnx not found above the test assembly");
    }
}
