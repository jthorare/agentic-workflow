using System.Runtime.InteropServices;

namespace Aw.Architecture.Tests;

/// <summary>A build that is not a publish copies only the native libraries this computer can load (#6304).</summary>
[Trait("Lane", "integration")]
public sealed class NativeAssetsTests
{
    private static readonly string[] _architectures = ["x64", "arm64"];

    [Fact]
    public void The_build_output_holds_native_libraries_of_this_platform_only()
    {
        var process = RuntimeInformation.ProcessArchitecture.ToString();
        var arch = _architectures.FirstOrDefault(name => string.Equals(name, process, StringComparison.OrdinalIgnoreCase));
        var systems = Systems();
        Assert.SkipWhen(arch is null || systems.Length == 0, "A platform the build rule does not know keeps every native library.");

        var own = systems.SelectMany(system => new[] { system, $"{system}-{arch}" }).Append("any").ToHashSet(StringComparer.Ordinal);
        var runtimes = new DirectoryInfo(Path.Join(AppContext.BaseDirectory, "runtimes"));
        var natives = runtimes.EnumerateDirectories()
            .Where(static rid => Directory.Exists(Path.Join(rid.FullName, "native")) && Directory.EnumerateFiles(Path.Join(rid.FullName, "native")).Any())
            .Select(static rid => rid.Name)
            .ToArray();

        Assert.NotEmpty(natives);
        Assert.DoesNotContain(natives, rid => !own.Contains(rid));
    }

    private static string[] Systems()
    {
        if (OperatingSystem.IsLinux())
        {
            return RuntimeInformation.RuntimeIdentifier.Contains("musl", StringComparison.Ordinal)
                ? ["linux-musl", "linux", "unix"]
                : ["linux", "unix"];
        }

        if (OperatingSystem.IsMacOS())
        {
            return ["osx", "unix"];
        }

        return OperatingSystem.IsWindows() ? ["win"] : [];
    }
}
