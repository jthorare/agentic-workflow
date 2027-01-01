using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Launch;

[Lane(TestLane.Unit)]
public sealed class CommandWorkTests
{
    [Theory]
    [InlineData("/opt/dotnet/dotnet build made-up.csproj")]
    [InlineData("bash /made/up/heavy --light dotnet test")]
    [InlineData("node /made/up/vitest.js run")]
    public void A_build_a_test_or_a_script_is_the_agents_own(string commandLine) => Expect.True(CommandWork.Is(commandLine));

    [Theory]
    [InlineData("dotnet exec /sdk/Roslyn/VBCSCompiler.dll -pipename:made-up")]
    [InlineData("/opt/bin/sindri serve")]
    [InlineData("tmux new-session -d -s made-up")]
    [InlineData("/Applications/Made Up.app/Contents/MacOS/editor")]
    [InlineData("java org.gradle.launcher.daemon.bootstrap.GradleDaemon")]
    [InlineData("node /made/up/nx/src/daemon/server/start.js")]
    [InlineData("node --max-old-space-size=4096 /made/up/nx/src/daemon/server/start.js")]
    [InlineData("python3 -m made_up.daemon")]
    [InlineData("dotnet exec /made/up/Foo.Daemon.dll")]
    [InlineData("/made/up/bin/python3 /made/up/bin/headroom proxy --port 1")]
    [InlineData("ollama serve")]
    [InlineData("-zsh")]
    [InlineData("")]
    public void What_others_may_use_is_not(string commandLine) => Expect.True(!CommandWork.Is(commandLine));
}
