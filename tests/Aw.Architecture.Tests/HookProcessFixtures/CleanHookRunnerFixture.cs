using System.Diagnostics;

namespace Aw.Architecture.Tests.HookProcessFixtures;

internal static class CleanHookRunnerFixture
{
    public static ProcessStartInfo Build(string file, string arg)
    {
        var psi = new ProcessStartInfo { FileName = file, UseShellExecute = false };
        psi.ArgumentList.Add(arg);
        return psi;
    }
}
