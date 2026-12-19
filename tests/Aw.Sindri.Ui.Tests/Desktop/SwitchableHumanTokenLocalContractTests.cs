using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Desktop;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Desktop;

/// <summary>The switchable human token bound to the token contract with no host picked: it is this computer's auth/human.token.</summary>
[Lane(TestLane.Integration)]
public sealed class SwitchableHumanTokenLocalContractTests : HumanTokenSourceContract, IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sindri-ui-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string TokenPath => Path.Combine(_dir, "home", "auth", "human.token");

    protected override IHumanTokenSource With(string? contents)
    {
        Write(TokenPath, contents);
        return new SwitchableHumanToken(new FileHumanToken(TokenPath), new RemoteHostFiles(Path.Combine(_dir, "home")), new CurrentHostSelection());
    }

    protected override void Rewrite(IHumanTokenSource source, string? contents) => Write(TokenPath, contents);

    internal static void Write(string path, string? contents)
    {
        if (contents is null)
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }

            return;
        }

        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!); // why: callers pass a path with a directory
        File.WriteAllText(path, contents);
    }
}
