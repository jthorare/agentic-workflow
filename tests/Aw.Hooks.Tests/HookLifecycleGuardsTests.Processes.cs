using Aw.Hooks.Core.Model;
using Aw.Hooks.Core.Ports;
using Aw.Hooks.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Hooks.Tests;

public sealed partial class HookLifecycleGuardsTests
{
    [Fact, Trait("Lane", "integration")]
    public async Task Common_Bash_calls_do_not_spawn_any_child_process()
    {
        var work = CreateTempDir();
        try
        {
            var runner = new CountingRunner();
            await using var provider = BuildProvider(work, registerHandlers: services => services.AddSingleton<IProcessRunner>(runner));
            const string Payload = """{"session_id":"bench","tool_name":"Bash","tool_input":{"command":"ls -la"}}""";
            for (var i = 0; i < 100; i++)
            {
                Assert.Equal(0, await RunCliAsync(provider, ["pre-tool-use", "--provider", "claude"], Payload));
            }

            Assert.Equal(0, runner.Starts);
            // A resolving push should reach the same process adapter. The command itself is only hook input.
            var git = Payload.Replace("ls -la", "git -C sub push origin HEAD", StringComparison.Ordinal);
            _ = await RunCliAsync(provider, ["pre-tool-use", "--provider", "claude"], git);
            Assert.Equal(1, runner.Starts);
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    private sealed class CountingRunner : IProcessRunner
    {
        private readonly ProcessRunner _inner = new();
        internal int Starts { get; private set; }

        public Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken)
        {
            Starts++;
            return _inner.RunAsync(request, cancellationToken);
        }
    }
}
