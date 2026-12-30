"""The sample's page: it asks the API behind it for the name."""
import http.server
import sys
import urllib.request


class Page(http.server.BaseHTTPRequestHandler):
    def do_GET(self):
        name = urllib.request.urlopen(f"http://127.0.0.1:{sys.argv[2]}/name").read().decode()
        self.send_response(200)
        self.end_headers()
        self.wfile.write(f"<h1>{name}</h1>".encode())


http.server.ThreadingHTTPServer(("127.0.0.1", int(sys.argv[1])), Page).serve_forever()
