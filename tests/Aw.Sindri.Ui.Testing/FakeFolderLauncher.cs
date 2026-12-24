using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Views;

namespace Aw.Sindri.Ui.Testing;

/// <summary>An in-memory folder launcher. Only valid local paths consume a configured reply.</summary>
internal sealed class FakeFolderLauncher : IFolderLauncher
{
    internal Queue<Task<bool>> Replies { get; } = [];

    internal string? LastPath { get; private set; }

    public Task<bool> OpenFolder(string path)
    {
        if (AvaloniaLauncher.LocalFolderPath(path) is not { } full)
        {
            return Task.FromResult(false);
        }

        LastPath = full;
        return Replies.TryDequeue(out var reply) ? reply : Task.FromResult(false);
    }
}
