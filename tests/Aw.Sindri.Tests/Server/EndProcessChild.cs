using System.Runtime.CompilerServices;
using Aw.Sindri.Infrastructure.Locks;

namespace Aw.Sindri.Tests.Server;

/// <summary>
/// This test program as the process that <see cref="ShutdownDeadlineTests"/> ends: started with <see cref="Argument"/>, it ends itself the way serve's
/// last resort does, before any test runs, with an exit handler that never returns.
/// </summary>
internal static class EndProcessChild
{
    internal const string Argument = "--aw-end-this-process";
    internal const int Code = 7;

    [ModuleInitializer]
    internal static void EndWhenAsked()
    {
        if (Environment.GetCommandLineArgs().Contains(Argument, StringComparer.Ordinal))
        {
            using var never = new ManualResetEventSlim();
            AppDomain.CurrentDomain.ProcessExit += (_, _) => never.Wait(CancellationToken.None);
            Libc.EndProcess(Code);
        }
    }
}
