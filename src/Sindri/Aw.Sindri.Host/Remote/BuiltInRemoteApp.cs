using System.Text;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Host.Remote;

/// <summary>
/// The page the remote port serves until the installable app ships (boards PR 13, the app is the next stage): one form that pairs this browser with the code
/// from 'sindri remote pair' and then says which device it is. Three files, no inline script or style, so the page's content policy is 'self' only.
/// </summary>
internal sealed class BuiltInRemoteApp : IRemoteAppAssets
{
    private const string Html = """
        <!doctype html>
        <html lang="en">
        <head>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <title>Sindri</title>
        <link rel="stylesheet" href="/app/app.css">
        </head>
        <body>
        <main>
        <h1>Sindri</h1>
        <p id="status" role="status" aria-live="polite">Checking this device…</p>
        <form id="pair" hidden>
        <label for="code">Pair code</label>
        <input id="code" name="code" autocomplete="one-time-code" autocapitalize="characters" spellcheck="false" required aria-describedby="hint">
        <p id="hint">On the host, run <code>sindri remote pair</code> and type the code it prints.</p>
        <label for="name">Device name</label>
        <input id="name" name="name" maxlength="64" autocomplete="off">
        <button type="submit">Pair this device</button>
        </form>
        </main>
        <script src="/app/app.js"></script>
        </body>
        </html>
        """;

    private const string Css = """
        :root { color-scheme: light dark; font: 16px/1.5 system-ui, sans-serif; }
        main { max-width: 26rem; margin: 3rem auto; padding: 0 1rem; }
        label { display: block; margin-top: 1rem; font-weight: 600; }
        input { width: 100%; box-sizing: border-box; padding: .6rem; font: inherit; }
        button { margin-top: 1.25rem; padding: .7rem 1rem; font: inherit; min-height: 44px; }
        #hint { margin: .25rem 0 0; font-size: .875rem; }
        :focus-visible { outline: 3px solid Highlight; outline-offset: 2px; }
        """;

    private const string Script = """
        (function () {
          'use strict';
          var status = document.getElementById('status');
          var form = document.getElementById('pair');
          function say(text) { status.textContent = text; }
          function session() {
            return fetch('/app/session', { credentials: 'same-origin' }).then(function (answer) {
              if (answer.ok) { return answer.json().then(function (device) { form.hidden = true; say('Paired as ' + device.name + '.'); }); }
              form.hidden = false;
              say(answer.status === 503 ? 'Remote access is off on the host.' : 'This device is not paired.');
            });
          }
          form.addEventListener('submit', function (event) {
            event.preventDefault();
            say('Pairing…');
            fetch('/app/pair', {
              method: 'POST',
              credentials: 'same-origin',
              headers: { 'Content-Type': 'application/json', 'X-Sindri-Remote': '1' },
              body: JSON.stringify({ code: form.elements.code.value, name: form.elements.name.value || null })
            }).then(function (answer) {
              if (answer.ok) { return session(); }
              return answer.json().then(function (problem) { say(problem.detail || 'Pairing failed.'); document.getElementById('code').focus(); });
            }).catch(function () { say('The host did not answer. Is the ssh tunnel up?'); });
          });
          session().catch(function () { say('The host did not answer. Is the ssh tunnel up?'); });
        }());
        """;

    private static readonly Dictionary<string, RemoteAppAsset> _files = new(StringComparer.Ordinal)
    {
        [string.Empty] = new("text/html; charset=utf-8", Encoding.UTF8.GetBytes(Html)),
        ["index.html"] = new("text/html; charset=utf-8", Encoding.UTF8.GetBytes(Html)),
        ["app.css"] = new("text/css; charset=utf-8", Encoding.UTF8.GetBytes(Css)),
        ["app.js"] = new("text/javascript; charset=utf-8", Encoding.UTF8.GetBytes(Script)),
    };

    public RemoteAppAsset? Find(string path) => _files.GetValueOrDefault(path ?? string.Empty);
}
