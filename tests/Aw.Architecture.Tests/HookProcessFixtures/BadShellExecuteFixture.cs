using System.Diagnostics;

namespace Aw.Architecture.Tests.HookProcessFixtures;

internal static class BadShellExecuteFixture
{
    public static ProcessStartInfo Build(string file, string arg)
    {
        var psi = new ProcessStartInfo { FileName = file, UseShellExecute = true };
        psi.ArgumentList.Add(arg);
        return psi;
    }
}
