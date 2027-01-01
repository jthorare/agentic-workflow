using System.Globalization;
using Aw.Hooks.Core.Errors;
using Aw.Hooks.Core.Ports;
using Aw.Kernel;

namespace Aw.Hooks.Infrastructure;

/// <summary>The agent configuration files on disk. A write goes to a new file beside the real one, which then takes its place.</summary>
/// <param name="clock">Names a backup.</param>
internal sealed class ProviderConfigFiles(TimeProvider clock) : IProviderConfigFiles
{
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const UnixFileMode AnyExecute = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;

    public Result<string?> Read(string path)
    {
        var target = Target(path);
        if (target.IsError)
        {
            return target.Error;
        }

        try
        {
            return Results.Success(File.Exists(target.Value) ? File.ReadAllText(target.Value) : null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Refused(path, e.Message);
        }
    }

    public Result<string> Write(string path, string text)
    {
        var target = Target(path);
        if (target.IsError)
        {
            return target.Error;
        }

        var file = target.Value;
        var staged = file + ".aw-" + Path.GetRandomFileName();
        try
        {
            if (File.Exists(file) && File.GetAttributes(file).HasFlag(FileAttributes.ReadOnly))
            {
                return Refused(path, "it is not writable");
            }

            _ = Directory.CreateDirectory(Path.GetDirectoryName(file) ?? ".");
            using (var writer = new StreamWriter(SafeRegularFile.CreateNewOwnerOnly(staged)))
            {
                writer.Write(text);
            }

            if (!OperatingSystem.IsWindows() && File.Exists(file))
            {
                File.SetUnixFileMode(staged, File.GetUnixFileMode(file));
            }

            File.Move(staged, file, overwrite: true);
            return file;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Refused(path, e.Message);
        }
        finally
        {
            SafeRegularFile.TryDelete(staged);
        }
    }

    public Result<string> Backup(string path)
    {
        var copy = path + ".aw-bak-" + clock.GetUtcNow().ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        try
        {
            File.Copy(path, copy, overwrite: true);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(copy, OwnerOnly);
            }

            return copy;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Refused(path, "no backup could be made: " + e.Message);
        }
    }

    public bool IsExecutable(string path) =>
        File.Exists(path) && (OperatingSystem.IsWindows() || (File.GetUnixFileMode(path) & AnyExecute) != UnixFileMode.None);

    // A dotfiles link stays a link: the write replaces what it points at. A link to nothing is refused, not silently replaced.
    private static Result<string> Target(string path)
    {
        try
        {
            if (new FileInfo(path).LinkTarget is null)
            {
                return Path.GetFullPath(path);
            }

            return File.ResolveLinkTarget(path, returnFinalTarget: true) is { Exists: true } real
                ? real.FullName
                : Refused(path, "it is a symlink to a file that is missing");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Refused(path, e.Message);
        }
    }

    private static Error Refused(string path, string why) =>
        HooksErrors.CorruptProviderConfig.With($"{path}: {why}; left it alone. Fix it, then run setup again");
}
