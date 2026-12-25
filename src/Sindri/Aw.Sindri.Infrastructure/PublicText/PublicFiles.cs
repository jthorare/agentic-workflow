using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.PublicText;

namespace Aw.Sindri.Infrastructure.PublicText;

internal sealed class PublicFiles : IPublicFiles
{
    private static readonly UTF8Encoding _strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public async ValueTask<Result<IReadOnlyDictionary<string, string>>> Read(string path, CancellationToken cancellationToken)
    {
        var full = Path.GetFullPath(path);
        var isFile = File.Exists(full);
        if (!isFile && !Directory.Exists(full))
        {
            return SindriErrors.PublicCheckImpossible.With("a path to check does not exist");
        }

        var every = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.None };
        var all = isFile ? [full] : Directory.EnumerateFiles(full, "*", every).Where(f => !Path.GetRelativePath(full, f).Split(Path.DirectorySeparatorChar).Contains(".git", StringComparer.Ordinal));
        var found = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in all)
        {
            var name = isFile ? Path.GetFileName(file) : Path.GetRelativePath(full, file).Replace(Path.DirectorySeparatorChar, '/');
            try
            {
                var text = _strict.GetString(await File.ReadAllBytesAsync(file, cancellationToken).ConfigureAwait(false));
                if (text.Contains('\0', StringComparison.Ordinal))
                {
                    return SindriErrors.PublicCheckImpossible.With("a file is not text, so it can't be checked");
                }

                found[name] = text;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or DecoderFallbackException)
            {
                return SindriErrors.PublicCheckImpossible.With($"a file can't be read as text ({e.GetType().Name})");
            }
        }

        return found.Count == 0 ? SindriErrors.PublicCheckImpossible.With("there is no file to check") : found;
    }

    public async ValueTask<Result<Unit>> Write(string folder, IReadOnlyDictionary<string, string> files, CancellationToken cancellationToken)
    {
        var full = Path.GetFullPath(folder);
        for (var at = new DirectoryInfo(full); at is not null; at = at.Parent)
        {
            var git = Path.Combine(at.FullName, ".git");
            if (Directory.Exists(git) || File.Exists(git))
            {
                return SindriErrors.PublicCheckImpossible.With("the folder is inside a git repo; export to a private folder outside any repo");
            }
        }

        try
        {
            if (Directory.Exists(full) && Directory.EnumerateFileSystemEntries(full).Any())
            {
                return SindriErrors.PublicCheckImpossible.With("the folder is not empty");
            }

            foreach (var (name, text) in files)
            {
                var path = Path.Combine(full, name);
                // why: the path is a file inside a folder, so it has a directory
                _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                await File.WriteAllTextAsync(path, text, _strict, cancellationToken).ConfigureAwait(false);
            }

            return Unit.Value;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.PublicCheckImpossible.With($"the folder can't be written ({e.GetType().Name})");
        }
    }
}
