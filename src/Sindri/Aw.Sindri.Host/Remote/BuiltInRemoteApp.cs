using System.Text;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Host.Remote;

/// <summary>
/// The page the remote port serves until the installable app ships (boards PR 13, the app is the next stage): one form that pairs this browser with the code
/// from 'sindri remote pair' and then says which device it is. Three files, no inline script or style, so the page's content policy is 'self' only.
/// </summary>
internal sealed class BuiltInRemoteApp : IRemoteAppAssets
{
    // why: the files are kept as lines joined with "\n", never a multi-line literal (MA0136), so the bytes served are the same on every OS
    private static readonly string _html = string.Join('\n',
        "<!doctype html>",
        "<html lang=\"en\">",
        "<head>",
        "<meta charset=\"utf-8\">",
        "<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">",
        "<title>Sindri</title>",
        "<link rel=\"stylesheet\" href=\"/app/app.css\">",
        "</head>",
        "<body>",
        "<main>",
        "<h1>Sindri</h1>",
        "<p id=\"status\" role=\"status\" aria-live=\"polite\">Checking this device…</p>",
        "<form id=\"pair\" hidden>",
        "<label for=\"code\">Pair code</label>",
        "<input id=\"code\" name=\"code\" autocomplete=\"one-time-code\" autocapitalize=\"characters\" spellcheck=\"false\" required aria-describedby=\"hint\">",
        "<p id=\"hint\">On the host, run <code>sindri remote pair</code> and type the code it prints.</p>",
        "<label for=\"name\">Device name</label>",
        "<input id=\"name\" name=\"name\" maxlength=\"64\" autocomplete=\"off\">",
        "<button type=\"submit\">Pair this device</button>",
        "</form>",
        "</main>",
        "<script src=\"/app/app.js\"></script>",
        "</body>",
        "</html>",
        string.Empty);

    private static readonly string _css = string.Join('\n',
        ":root { color-scheme: light dark; font: 16px/1.5 system-ui, sans-serif; }",
        "main { max-width: 26rem; margin: 3rem auto; padding: 0 1rem; }",
        "label { display: block; margin-top: 1rem; font-weight: 600; }",
        "input { width: 100%; box-sizing: border-box; padding: .6rem; font: inherit; }",
        "button { margin-top: 1.25rem; padding: .7rem 1rem; font: inherit; min-height: 44px; }",
        "#hint { margin: .25rem 0 0; font-size: .875rem; }",
        ":focus-visible { outline: 3px solid Highlight; outline-offset: 2px; }",
        string.Empty);

    // The page keeps the device's credential in localStorage (an origin's storage: this host and this port), under the install id the readiness answer names,
    // and sends it in a header. It writes text with textContent only, and the content policy lets no inline script and no script of another origin run.
    private static readonly string _script = string.Join('\n',
        "(function () {",
        "  'use strict';",
        "  var status = document.getElementById('status');",
        "  var form = document.getElementById('pair');",
        "  var key = null;",
        "  function say(text) { status.textContent = text; }",
        "  function down() { say('The host did not answer. Is the ssh tunnel up?'); }",
        "  function unpaired(code) {",
        "    form.hidden = false;",
        "    say(code === 503 ? 'Remote access is off on the host.' : 'This device is not paired.');",
        "  }",
        "  function session() {",
        "    var credential = key && localStorage.getItem(key);",
        "    if (!credential) { unpaired(401); return Promise.resolve(); }",
        "    return fetch('/app/session', { credentials: 'omit', cache: 'no-store', headers: { 'Authorization': 'Bearer ' + credential } }).then(function (answer) {",
        "      if (answer.ok) { return answer.json().then(function (device) { form.hidden = true; say('Paired as ' + device.name + '.'); }); }",
        "      if (answer.status === 401) { localStorage.removeItem(key); }",
        "      unpaired(answer.status);",
        "    });",
        "  }",
        "  form.addEventListener('submit', function (event) {",
        "    event.preventDefault();",
        "    if (!key) { down(); return; }",
        "    say('Pairing…');",
        "    fetch('/app/pair', {",
        "      method: 'POST',",
        "      credentials: 'omit',",
        "      cache: 'no-store',",
        "      headers: { 'Content-Type': 'application/json', 'X-Sindri-Remote': '1' },",
        "      body: JSON.stringify({ code: form.elements.code.value, name: form.elements.name.value || null })",
        "    }).then(function (answer) {",
        "      if (answer.ok) { return answer.json().then(function (paired) { localStorage.setItem(key, paired.token); form.reset(); return session(); }); }",
        "      return answer.json().then(function (problem) { say(problem.detail || 'Pairing failed.'); document.getElementById('code').focus(); });",
        "    }).catch(down);",
        "  });",
        "  fetch('/app/ready', { credentials: 'omit', cache: 'no-store' }).then(function (answer) {",
        "    if (!answer.ok) { unpaired(answer.status); return null; }",
        "    return answer.json().then(function (ready) {",
        "      if (ready.service !== 'sindri-remote' || !/^[0-9a-f]{32}$/.test(ready.installId)) { say('This address is not Sindri.'); return null; }",
        "      key = 'sindri.device.' + ready.installId;",
        "      return session();",
        "    });",
        "  }).catch(down);",
        "}());",
        string.Empty);

    private static readonly Dictionary<string, RemoteAppAsset> _files = new(StringComparer.Ordinal)
    {
        [string.Empty] = new("text/html; charset=utf-8", Encoding.UTF8.GetBytes(_html)),
        ["index.html"] = new("text/html; charset=utf-8", Encoding.UTF8.GetBytes(_html)),
        ["app.css"] = new("text/css; charset=utf-8", Encoding.UTF8.GetBytes(_css)),
        ["app.js"] = new("text/javascript; charset=utf-8", Encoding.UTF8.GetBytes(_script)),
    };

    public RemoteAppAsset? Find(string path) => _files.GetValueOrDefault(path ?? string.Empty);
}
