using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Launch;

[Lane(TestLane.Unit)]
public sealed class SharedServersTests
{
    [Theory]
    [InlineData("/opt/dotnet/dotnet exec /sdk/Roslyn/VBCSCompiler.dll -pipename:made-up")]
    [InlineData("/sdk/Roslyn/VBCSCompiler -pipename:made-up")]
    [InlineData("dotnet /sdk/MSBuild.dll /nologo /nodemode:1 /nodeReuse:true /low:false")]
    [InlineData("/sdk/MSBuild /nodemode:8")]
    [InlineData("dotnet exec /sdk/rzc.dll server -p made-up")]
    [InlineData("/opt/bin/sindri serve")]
    [InlineData("/opt/bin/sindri-server serve")]
    public void A_server_others_use_is_left(string commandLine) => Expect.True(SharedServers.Is(commandLine));

    [Theory]
    [InlineData("dotnet build -nodeReuse:true")]
    [InlineData("dotnet /sdk/MSBuild.dll made-up.csproj /nodeReuse:true")]
    [InlineData("dotnet /sdk/MSBuild.dll /nodemode:1 /nodeReuse:false")]
    [InlineData("claude find out why /sdk/VBCSCompiler.dll and /nodemode:8 stay behind")]
    [InlineData("bash -c dotnet exec /sdk/VBCSCompiler.dll")]
    [InlineData("dotnet exec /sdk/Roslyn/csc.dll /noconfig")]
    [InlineData("sindri status")]
    [InlineData("")]
    public void Anything_else_is_ended(string commandLine) => Expect.True(!SharedServers.Is(commandLine));
}
