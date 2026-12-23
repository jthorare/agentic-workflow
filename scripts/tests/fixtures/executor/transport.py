"""Local protocol fixtures. No provider configuration or real credentials."""
import base64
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
        self.server.sessions.append((self.headers.get("Mcp-Session-Id"), self.headers.get("MCP-Protocol-Version")))
        self.send_response(self.server.status)
        stream = self.server.status == 200 and frame["id"] == 1
        self.send_header("Content-Type", "text/event-stream" if stream else "application/json")
        if self.server.status == 200:
            self.send_header("Mcp-Session-Id", "session-1")
        self.send_header("Location", "/untrusted")
        self.end_headers()
        if self.server.status == 201:
            error = dict(code=-32001, message=self.headers["Authorization"])
            self.wfile.write(json.dumps(dict(jsonrpc="2.0", id=frame["id"], error=error)).encode())
        elif self.server.status == 200:
            reply = json.dumps(dict(jsonrpc="2.0", id=frame["id"], result=dict(protocolVersion="2025-06-18")))
            if stream:
                note = json.dumps(dict(jsonrpc="2.0", method="notifications/message"))
                reply = "event: message\ndata: " + note + "\n\nevent: message\ndata: " + reply + "\n\n"
            self.wfile.write(reply.encode())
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


def broker(sock, grants, authorities):
    for ca in authorities:
        conn, _ = sock.accept()
        with conn, conn.makefile("rb") as reader:
            if reader.readline() != b"OPEN 1 " + base64.b64encode(os.getcwd().encode()) + b"\n":
                continue
            conn.sendall(b"CA " + base64.b64encode(ssl.PEM_cert_to_DER_cert(ca.read_text())) + b"\n")
            for line in reader:
                assert line == b"AUTHORIZE\n"
                grants.append(line)
                conn.sendall(b"DENIED\n" if len(grants) == 7 else
                             ("BEARER fixture-" + str(len(grants)) + "\n").encode())


def run(folder, server, sock):
    grants = []
    server.calls = []
    server.sessions = []
    server.status = 200
    trusted, key = certificate(folder, "trusted", "127.0.0.1")
    foreign, _ = certificate(folder, "foreign", "127.0.0.1")
    wrong_ip, wrong_key = certificate(folder, "wrong", "127.0.0.2")

    authorities = [wrong_ip, foreign, trusted, trusted, trusted, trusted, trusted, trusted]
    threading.Thread(target=broker, args=(sock, grants, authorities), daemon=True).start()

    def check(*expected):
        frames = [dict(jsonrpc="2.0", id=i, method="tools/call",
                       params=dict(name="search", arguments={})) for i in range(len(expected))]
        data = "".join(json.dumps(frame) + "\n" for frame in frames)
        result = subprocess.run([sys.argv[1], sock.getsockname()], input=data, text=True,
                                capture_output=True, timeout=30, env={**os.environ, "HOME": str(folder)})
        assert "fixture-" not in result.stdout + result.stderr
        assert "private-error-body" not in result.stdout + result.stderr
        assert result.returncode == 0, result.stderr
        replies = [json.loads(line) for line in result.stdout.splitlines()]
        assert len(replies) == len(expected)
        for i, success in enumerate(expected):
            assert replies[i]["id"] == i and ("result" in replies[i]) == success, replies

    context = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
    context.load_cert_chain(wrong_ip, wrong_key)
    server.socket = context.wrap_socket(server.socket, server_side=True)
    threading.Thread(target=server.serve_forever, daemon=True).start()
    check(False)
    context.load_cert_chain(trusted, key)
    check(False)
    assert not grants and not server.calls
    for status in [307, 401, 503, 201]:
        server.status = status
        check(False)
    server.status = 200
    check(True, True, False, False)
    assert server.sessions[-1] == ("session-1", "2025-06-18"), server.sessions
    duplicate = subprocess.run([sys.argv[1], sock.getsockname()], input='{"jsonrpc":"2.0","id":1,"id":2,"method":"x"}\n',
                               text=True, capture_output=True, timeout=30, env={**os.environ, "HOME": str(folder)})
    assert duplicate.returncode == 0, duplicate.stderr
    assert json.loads(duplicate.stdout)["error"]["code"] == -32700, duplicate.stdout
    server.shutdown()
    assert len(grants) == 7
    assert server.calls == ["Bearer fixture-" + str(i) for i in range(1, 7)], server.calls
    print("PASS: IP, trust anchor, renewal and denial in one session, redirects, 401, 503, redaction, single dispatch, "
          "session and protocol headers, event-stream replies, duplicate keys")


with tempfile.TemporaryDirectory(dir="/tmp") as tmp, socket.socket(socket.AF_UNIX) as channel:
    channel.bind(tmp + "/broker")
    channel.listen()
    with http.server.HTTPServer(("127.0.0.1", 4312), Listener) as listener:
        run(Path(tmp), listener, channel)
