using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Desktop;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Desktop;

/// <summary>The switchable human token bound to the same contract with a host picked: it is remote/hosts/&lt;host&gt;/device.token.</summary>
[Lane(TestLane.Integration)]
public sealed class SwitchableHumanTokenHostContractTests : HumanTokenSourceContract, IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sindri-ui-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string TokenPath => Path.Combine(_dir, "remote", "hosts", "box", "device.token");

    protected override IHumanTokenSource With(string? contents)
    {
        SwitchableHumanTokenLocalContractTests.Write(TokenPath, contents);
        var selection = new CurrentHostSelection();
        selection.Set("box");
        return new SwitchableHumanToken(new FileHumanToken(Path.Combine(_dir, "auth", "human.token")), new RemoteHostFiles(_dir), selection);
    }

    protected override void Rewrite(IHumanTokenSource source, string? contents) => SwitchableHumanTokenLocalContractTests.Write(TokenPath, contents);
}
