using System.Globalization;
using Aw.Sindri.Ui.Api.Sessions;

namespace Aw.Sindri.Ui.ViewModels.Agents;

/// <summary>Names and locations shared by live rows and the session sheet.</summary>
internal static class SessionPresentation
{
    internal static string Host(SessionHostView host) =>
        Known(host.Label) ?? Known(host.Terminal) ?? string.Empty;

    private static string? Known(string? value) =>
        string.IsNullOrWhiteSpace(value) || string.Equals(value, "unknown", StringComparison.OrdinalIgnoreCase) ? null : value;

    internal static string Folder(string path) => Path.GetFileName(path.TrimEnd('/', '\\'));

    internal static string Repo(SessionRowView row) =>
        string.Join(' ', new[] { row.Repo, Folder(row.Worktree ?? string.Empty) }.Where(p => !string.IsNullOrWhiteSpace(p)));

    internal static string Title(SessionRowView row, string? directory = null)
    {
        if (!string.IsNullOrWhiteSpace(row.Title))
        {
            return row.Title;
        }

        var name = Repo(row);
        if (name.Length == 0)
        {
            name = Folder(directory ?? string.Empty);
        }

        if (name.Length == 0)
        {
            name = Host(row.Host);
        }

        if (row.StartedAt is { } start)
        {
            var time = start.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            return name.Length == 0 ? time : name + " · " + time;
        }

        return name.Length == 0 ? row.ProviderLabel : name;
    }
}
