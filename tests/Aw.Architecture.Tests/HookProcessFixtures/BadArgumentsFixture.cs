using System.Diagnostics;

namespace Aw.Architecture.Tests.HookProcessFixtures;

internal static class BadArgumentsFixture
{
    public static ProcessStartInfo Build(string file, string args) =>
        new() { FileName = file, Arguments = args, UseShellExecute = false };
}
