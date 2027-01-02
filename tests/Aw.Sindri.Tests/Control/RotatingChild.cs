using System.Runtime.CompilerServices;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Control;

namespace Aw.Sindri.Tests.Control;

/// <summary>
/// This test program as a serve that rotates its log: started with <see cref="Argument"/> and Sindri's home, it writes before and after a rotation through
/// the console and through a console stream it opened before (the duplicates .NET makes), then exits before any test runs.
/// </summary>
internal static class RotatingChild
{
    internal const string Argument = "--aw-rotate-this-log";

    [ModuleInitializer]
    internal static void RotateWhenAsked()
    {
        var arguments = Environment.GetCommandLineArgs();
        var at = Array.IndexOf(arguments, Argument);
        if (at < 0)
        {
            return;
        }

        using var early = new StreamWriter(Console.OpenStandardError()) { AutoFlush = true };
        Console.Error.WriteLine("console before");
        early.WriteLine("stream before");
        var rotated = new ServeLogRotation(new SindriSettings(arguments[at + 1], string.Empty), limit: 1, standard: [1, 2]).Rotate();
        Console.Error.WriteLine("console after");
        early.WriteLine("stream after");
        Environment.Exit(rotated ? 0 : 3);
    }
}
