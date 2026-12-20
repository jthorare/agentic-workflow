using Aw.Kernel.Testing;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Boards;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Testing.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The restore contract over the `rex` CLI adapter and a scripted `rex` (issue 5537): no real session is touched.</summary>
[Trait("Lane", "unit")]
public sealed class RexCliWallRestoreContractTests : RexWallRestoreContract, IDisposable
{
    private readonly string _binDir = Path.Combine(Path.GetTempPath(), "aw-rex-restore-contract-" + RealTime.NewGuid().ToString("N"));

    public RexCliWallRestoreContractTests()
    {
        _ = Directory.CreateDirectory(_binDir);
        File.WriteAllText(Path.Combine(_binDir, "rex"), "#!/bin/sh\nexit 0\n");
    }

    public void Dispose() => Directory.Delete(_binDir, recursive: true);

    /// <inheritdoc/>
    protected override IRexWallRestore Create(string? blockSession) =>
        new RexCliWallRestore(new OneBlockRex(blockSession), name => name == "PATH" ? _binDir : null, systemFolders: []);

    // A Rex holding blk-1 alone in window win-1 of the given session; every change succeeds.
    private sealed class OneBlockRex(string? session) : IToolRunner
    {
        public ToolRun Run(string file, IReadOnlyList<string> arguments, TimeSpan timeout, ToolRunOptions? options = null, CancellationToken cancellationToken = default)
        {
            var line = string.Join(' ', arguments.SkipWhile(static a => a.StartsWith("--", StringComparison.Ordinal) || a == "3s"));
            return line switch
            {
                "version" => Ok("rex 1.0.1\n"),
                _ when line.StartsWith("block inspect", StringComparison.Ordinal) => session is null
                    ? new ToolRun(ToolOutcome.Exited, 1, string.Empty, "no")
                    : Ok($$$"""{"session_id":"{{{session}}}","block":{"block_id":"blk-1","window_id":"win-1","owner":"client-app"}}"""),
                _ when line.StartsWith("block ls -A", StringComparison.Ordinal) => Ok(string.Empty),
                _ when line.StartsWith("block ls -s", StringComparison.Ordinal) => Ok("""{"blocks":[{"block_id":"blk-1"}]}"""),
                _ => Ok("ok\n"),
            };
        }

        private static ToolRun Ok(string output) => new(ToolOutcome.Exited, 0, output, string.Empty);
    }
}
