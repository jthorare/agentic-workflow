"""Local protocol fixtures. No provider configuration or real credentials."""
import http.server
import json
import os
from pathlib import Path
import socket
import ssl
import subprocess
import sys
import tempfile
import threading


class Listener(http.server.BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def do_POST(self):
        assert self.path == "/mcp"
        frame = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
        self.server.calls.append(self.headers.get("Authorization"))
        self.send_response(self.server.status)
        self.send_header("Content-Type", "application/json")
        self.send_header("Location", "/untrusted")
        self.end_headers()
        if self.server.status == 200:
            self.wfile.write(json.dumps(dict(jsonrpc="2.0", id=frame["id"], result={})).encode())
        else:
            self.wfile.write(b"private-error-body")


def certificate(folder, name, ip):
    config = folder / "openssl.cnf"
    config.write_text("[req]\ndistinguished_name=dn\nx509_extensions=ext\n[dn]\n"
                      "[ext]\nbasicConstraints=critical,CA:TRUE\nsubjectAltName=IP:" + ip + "\n")
    cert, key = folder / (name + ".pem"), folder / (name + ".key")
    subprocess.run(["openssl", "req", "-new", "-x509", "-newkey", "rsa:2048", "-nodes",
                    "-days", "1", "-subj", "/CN=fixture", "-config", config,
                    "-keyout", key, "-out", cert], check=True, stderr=subprocess.PIPE)
    return cert, key


def broker(sock, grants):
    while True:
        conn, _ = sock.accept()
        with conn, conn.makefile("rb") as reader:
            if reader.readline() != b"OPEN 1\n":
                continue
            conn.sendall(b"OK\n")
            for line in reader:
                assert line == b"AUTHORIZE\n"
                grants.append(line)
                conn.sendall(b"DENIED\n" if len(grants) == 5 else
                             ("BEARER fixture-" + str(len(grants)) + "\n").encode())


def run(folder, server, sock):
    grants = []
    threading.Thread(target=broker, args=(sock, grants), daemon=True).start()
    threading.Thread(target=server.serve_forever, daemon=True).start()
    server.calls = []
    server.status = 200
    trusted, key = certificate(folder, "trusted", "127.0.0.1")
    foreign, _ = certificate(folder, "foreign", "127.0.0.1")
    wrong_ip, wrong_key = certificate(folder, "wrong", "127.0.0.2")

    def check(anchor, success, frame_id):
        command = [sys.argv[1], str(anchor), sock.getsockname()]
        frame = dict(jsonrpc="2.0", id=frame_id, method="tools/call",
                     params=dict(name="search", arguments={}))
        result = subprocess.run(command, input=json.dumps(frame) + "\n", text=True,
                                capture_output=True, timeout=15, env={**os.environ, "HOME": str(folder)})
        assert "fixture-" not in result.stdout + result.stderr
        assert "private-error-body" not in result.stdout + result.stderr
        assert result.returncode == 0, result.stderr
        reply = json.loads(result.stdout)
        assert reply["id"] == frame_id and ("result" in reply) == success, reply

    context = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
    context.load_cert_chain(wrong_ip, wrong_key)
    server.socket = context.wrap_socket(server.socket, server_side=True)
    check(wrong_ip, False, 1)
    context.load_cert_chain(trusted, key)
    check(foreign, False, 2)
    assert not grants and not server.calls
    for index, status in enumerate([200, 307, 401, 503, 200], 3):
        server.status = status
        check(trusted, index == 3, index)
    assert len(grants) == 5
    assert server.calls == ["Bearer fixture-" + str(i) for i in range(1, 5)], server.calls
    print("PASS: IP, trust anchor, broker denial, redirects, 401, 503, redaction, single dispatch")


with tempfile.TemporaryDirectory(dir="/tmp") as tmp, socket.socket(socket.AF_UNIX) as channel:
    channel.bind(tmp + "/broker")
    channel.listen()
    with http.server.HTTPServer(("127.0.0.1", 4312), Listener) as listener:
        run(Path(tmp), listener, channel)
