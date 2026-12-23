using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Host.Remote;

/// <summary>
/// The page the remote port serves to a paired phone's browser: it pairs with the code from 'sindri remote pair' and then shows the boards, the PRs left
/// behind and the sessions with their live terminals. Four files embedded from App/, no inline script or style, so the page's content policy is 'self' only.
/// </summary>
internal sealed class BuiltInRemoteApp : IRemoteAppAssets
{
    // The page's files are embedded from App/ (LF on every OS, .gitattributes). The page's script keeps the credential in localStorage and writes text with textContent only.
    private static readonly Dictionary<string, RemoteAppAsset> _files = new(StringComparer.Ordinal)
    {
        [string.Empty] = Embedded("index.html", "text/html; charset=utf-8"),
        ["index.html"] = Embedded("index.html", "text/html; charset=utf-8"),
        ["app.css"] = Embedded("app.css", "text/css; charset=utf-8"),
        ["terminal.js"] = Embedded("terminal.js", "text/javascript; charset=utf-8"),
        ["app.js"] = Embedded("app.js", "text/javascript; charset=utf-8"),
    };

    public RemoteAppAsset? Find(string path) => _files.GetValueOrDefault(path ?? string.Empty);

    private static RemoteAppAsset Embedded(string name, string contentType)
    {
        using var stream = typeof(BuiltInRemoteApp).Assembly.GetManifestResourceStream("remote-app/" + name)
            ?? throw new InvalidOperationException($"the build left out the remote app's {name}");
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return new(contentType, bytes.ToArray());
    }
}
