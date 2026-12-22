import assert from "node:assert/strict";
import { test } from "node:test";

import { probeSession } from "./session-probe.mjs";

const answering = (status) => async () => ({ status });

test("200 and 401 both pass: the API answered", async () => {
  assert.deepEqual(await probeSession("http://localhost:3000", { fetchImpl: answering(200) }), { ok: true });
  assert.deepEqual(await probeSession("http://localhost:3000", { fetchImpl: answering(401) }), { ok: true });
});

test("a 5xx fails with the status in the reason", async () => {
  const result = await probeSession("http://localhost:3000", { fetchImpl: answering(503) });
  assert.equal(result.ok, false);
  assert.match(result.reason, /503/);
});

test("a refused connection fails with the url in the reason", async () => {
  const result = await probeSession("http://localhost:3000", {
    fetchImpl: async () => {
      throw new Error("ECONNREFUSED");
    },
  });
  assert.equal(result.ok, false);
  assert.match(result.reason, /localhost:3000\/api\/auth\/get-session.*ECONNREFUSED/);
});
