import http from "node:http";

const port = Number(process.argv[2] ?? process.env.PORT ?? 3000);
const items = [{ sku: "widget-1", qty: 2 }, { sku: "widget-2", qty: 1 }];

const server = http.createServer((req, res) => {
  const url = req.url ?? "/";
  if (url === "/health") {
    res.writeHead(200, { "content-type": "application/json" });
    res.end(JSON.stringify({ ok: true, archetype: "spa-demo" }));
    return;
  }
  if (url === "/api/items") {
    res.writeHead(200, { "content-type": "application/json" });
    res.end(JSON.stringify({ count: items.length, items }));
    return;
  }
  res.writeHead(200, { "content-type": "text/html; charset=utf-8" });
  res.end("<!doctype html><html><body><main id=\"app\"><h1>Acme SPA Demo</h1></main></body></html>");
});

server.listen(port, "127.0.0.1");
