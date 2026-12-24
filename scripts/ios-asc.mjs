#!/usr/bin/env node
// scripts/ios-asc.mjs next-build-number: the highest build number App Store Connect has for the app, plus 1, on stdout.
// Reads APPLE ids from AW_ASC_KEY_ID, AW_ASC_ISSUER_ID and AW_ASC_BUNDLE_ID and the key file from AW_ASC_KEY_FILE
// (scripts/ios-release.sh sets them for this one call). It only reads, and it prints no id and no token.
// AW_ASC_API_BASE replaces Apple's address with a loopback one (tests only). Exit 0, or 1 with "error: ..." on stderr.
import { readFileSync } from "node:fs";
import { createPrivateKey, sign } from "node:crypto";

const fail = (message) => { process.stderr.write(`error: ${message}\n`); process.exit(1); };
const { AW_ASC_KEY_ID: keyId, AW_ASC_ISSUER_ID: issuer, AW_ASC_BUNDLE_ID: bundle, AW_ASC_KEY_FILE: keyFile } = process.env;
if (process.argv[2] !== "next-build-number" || process.argv.length !== 3) fail("usage: ios-asc.mjs next-build-number");
if (!keyId || !issuer || !bundle || !keyFile) fail("run it through scripts/ios-release.sh");

const base = new URL(process.env.AW_ASC_API_BASE || "https://api.appstoreconnect.apple.com");
if (process.env.AW_ASC_API_BASE && base.hostname !== "127.0.0.1") fail("AW_ASC_API_BASE is for tests and must be on 127.0.0.1");

function token() {
  let key;
  try { key = createPrivateKey(readFileSync(keyFile)); } catch { fail("AuthKey.p8 is missing or is not a private key"); }
  const part = (value) => Buffer.from(JSON.stringify(value)).toString("base64url");
  const now = Math.floor(Date.now() / 1000);
  const text = `${part({ alg: "ES256", kid: keyId, typ: "JWT" })}.${part({ iss: issuer, iat: now, exp: now + 600, aud: "appstoreconnect-v1" })}`;
  return `${text}.${sign("sha256", Buffer.from(text), { key, dsaEncoding: "ieee-p1363" }).toString("base64url")}`;
}

const jwt = token();
async function get(url) {
  // the token goes to this host only: a next page somewhere else is not followed, and neither is a redirect
  if (url.origin !== base.origin) fail("App Store Connect pointed to a page on another host");
  let response;
  try {
    response = await fetch(url, { headers: { Authorization: `Bearer ${jwt}` }, redirect: "error", signal: AbortSignal.timeout(60_000) });
  } catch (error) { fail(`App Store Connect did not answer (${error.cause?.code ?? error.name})`); }
  const json = await response.json().catch(() => ({}));
  if (!response.ok) fail(`App Store Connect answered ${response.status} to ${url.pathname}: ${(json.errors ?? []).map((e) => e.detail).join("; ")}`);
  return json;
}

const apps = await get(new URL(`/v1/apps?filter[bundleId]=${encodeURIComponent(bundle)}&limit=200`, base));
const app = apps.data?.find((a) => a.attributes?.bundleId === bundle); // the filter may also give an app whose id only looks like it
if (!app) fail("App Store Connect has no app with the BUNDLE_ID of release.conf: make it under Apps first");
let highest = 0;
let next = new URL(`/v1/builds?filter[app]=${encodeURIComponent(app.id)}&fields[builds]=version&limit=200`, base);
for (let page = 0; next; page += 1) {
  if (page === 100) fail("App Store Connect gave more than 100 pages of builds");
  const body = await get(next);
  for (const build of body.data ?? []) {
    const version = build.attributes?.version ?? "";
    if (/^\d{1,15}$/.test(version)) highest = Math.max(highest, Number(version)); // a build like 1.2.3 is not ours to count
  }
  next = body.links?.next ? new URL(body.links.next, base) : null;
}
process.stdout.write(`${highest + 1}\n`);
