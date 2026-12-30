"""The sample's API: /health answers when it is ready, /name says which folder it runs in."""
import http.server
import os
import pathlib
import subprocess
import sys


class Api(http.server.BaseHTTPRequestHandler):
    def do_GET(self):
        body = (pathlib.Path("built.txt").read_text() if self.path == "/name" else "ok").encode()
        self.send_response(200)
        self.end_headers()
        self.wfile.write(body)


# a child of its own in another session, as a dev server's watcher can be: Stop has to find it too
subprocess.Popen(["sleep", "600"], start_new_session=True)
print("greeting is " + os.environ["GREETING"], flush=True)
http.server.ThreadingHTTPServer(("127.0.0.1", int(sys.argv[1])), Api).serve_forever()
