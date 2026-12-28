// page-part.js (issue 7048) on a small model of a page: it names each kind of part, reads nothing a person typed and changes nothing.
// The model answers only what the script may ask. Setting anything, adding a listener or reading a typed value throws, and the script then answers "null".
// What only a real engine shows (hit testing, scrolling, that the page notices nothing) is not here: docs/csharp/sindri-ui.md names it.
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import test from "node:test";
import vm from "node:vm";

const source = readFileSync(new URL("../../src/Sindri/Aw.Sindri.Ui/ViewModels/Workshop/page-part.js", import.meta.url), "utf8");
const script = source.slice(source.indexOf("(function")).trimEnd();
const TYPED = "hunter2-very-secret";
const WIDE = 800, HIGH = 900;

const attributeRule = /\[([\w-]+)(?:="([^"]*)")?\]/g;

function matchesOne(element, selector) {
  const steps = selector.trim().split(/\s+/);
  const last = steps.pop();
  if (steps.length) {
    let up = element.parentElement;
    while (up && !matchesOne(up, steps.join(" "))) up = up.parentElement;
    if (!up) return false;
  }
  const tag = /^[a-z][\w-]*/i.exec(last)?.[0];
  if (tag && tag.toUpperCase() !== element.tagName.toUpperCase()) return false;
  if (last.includes(":disabled") && !element.disabled) return false;
  return [...last.matchAll(attributeRule)].every(([, name, value]) => element.hasAttribute(name) && (value === undefined || element.getAttribute(name) === value));
}

function guard(target, what) {
  return new Proxy(target, {
    get(object, key) {
      if (key in object || typeof key === "symbol") return object[key];
      throw new Error(`the script used ${what}.${String(key)}, which this model does not allow`);
    },
    set(object, key) { throw new Error(`the script changed ${what}.${String(key)}`); },
  });
}

/** One element: its attributes, `box` as [left, top, width, height], `style`, `shadow` (its open shadow root) and `frame` (its document). */
function h(tag, { box = [0, 0, 0, 0], style = {}, shadow = null, frame, type, labels, typed, ...attributes } = {}, ...children) {
  const element = {
    nodeType: 1, tagName: ["svg", "circle"].includes(tag) ? tag : tag.toUpperCase(), type: type ?? (tag === "input" ? "text" : undefined), labels,
    style, box, disabled: "disabled" in attributes, isContentEditable: attributes.contenteditable === "true", clientLeft: 3, clientTop: 3,
    parentElement: null, firstChild: null, nextSibling: null, shadowRoot: shadow,
    getAttribute: (name) => name in attributes ? String(attributes[name]) : null,
    hasAttribute: (name) => name in attributes,
    getBoundingClientRect: () => ({ left: box[0], top: box[1], right: box[0] + box[2], bottom: box[1] + box[3], width: box[2], height: box[3] }),
    get value() { throw new Error("the script read what a person typed"); },
    get firstElementChild() { return this.all.find((n) => n.nodeType === 1) ?? null; },
    get nextElementSibling() { let n = this.nextSibling; while (n && n.nodeType !== 1) n = n.nextSibling; return n; },
    get textContent() { return this.all.map((n) => n.nodeType === 3 ? n.nodeValue : n.textContent).join(""); },
    get contentDocument() { if (frame === "other origin") throw new Error("blocked"); return frame ?? null; },
    matches: (selector) => selector.split(",").some((one) => matchesOne(self, one)),
    closest(selector) { let n = self; while (n && !n.matches(selector)) n = n.parentElement; return n; },
    querySelectorAll: (selector) => below(self).filter((n) => n.matches(selector)),
    querySelector: (selector) => below(self).find((n) => n.matches(selector)) ?? null,
    getRootNode: () => self.root,
    contains: (other) => other === self || below(self).includes(other),
    get ownerDocument() { return { defaultView: { getComputedStyle: (e) => ({ display: ["B", "SPAN", "A"].includes(e.tagName) ? "inline" : "block", visibility: "visible", pointerEvents: "auto", ...e.style }) } }; },
    all: [], root: null,
  };
  const self = guard(element, `<${tag}>`);
  element.all = [...children, ...(typed ? [typed] : [])].map((child) => typeof child === "string" ? { nodeType: 3, nodeValue: child, nextSibling: null } : child);
  element.all.forEach((child, i) => {
    inner(child).nextSibling = element.all[i + 1] ?? null;
    if (child.nodeType === 1) inner(child).parentElement = self;
  });
  element.firstChild = element.all[0] ?? null;
  targets.set(self, element);
  return self;
}

const targets = new WeakMap();
const inner = (node) => targets.get(node) ?? node;
const below = (element) => element.all.filter((n) => n.nodeType === 1).flatMap((n) => [n, ...below(n)]);

/** A document or a shadow root over some elements. */
function rootOf(...elements) {
  const everything = elements.flatMap((n) => [n, ...below(n)]);
  const root = guard({
    querySelectorAll: (selector) => everything.filter((n) => n.matches(selector)),
    getElementById: (id) => everything.find((n) => n.getAttribute("id") === id) ?? null,
    elementFromPoint: (x, y) => everything.findLast((n) => {
      const box = n.getBoundingClientRect();
      return n.style.pointerEvents !== "none" && x >= box.left && x < box.right && y >= box.top && y < box.bottom;
    }) ?? null,
  }, "document");
  everything.forEach((n) => { inner(n).root = root; });
  return root;
}

function run(call, hash, ...elements) {
  const window = guard({ innerWidth: WIDE, innerHeight: HIGH, location: guard({ pathname: "/shop/checkout", hash }, "location") }, "window");
  return vm.runInNewContext(`(${script})(${call})`, { window, document: rootOf(...elements) });
}

const raw = (x, y, ...elements) => run(`${x / WIDE}, ${y / HIGH}`, "", ...elements);

function part(x, y, ...elements) {
  const answer = raw(x, y, ...elements);
  assert.notEqual(answer, "null", "no part was named");
  return JSON.parse(answer);
}

const some = (all, ...names) => Object.fromEntries(names.map((name) => [name, all[name]]));

test("a press on the word or the icon in a button names the button and what is around it", () => {
  const page = () => h("main", { id: "checkout", box: [0, 0, 800, 100] },
    h("button", { id: "pay", "data-testid": "pay-now", box: [10, 10, 100, 30] },
      h("svg", { box: [12, 12, 20, 20] }, h("circle", { box: [12, 12, 20, 20] })), " Pay ", h("b", { box: [60, 12, 30, 20] }, "now")));
  for (const [x, y] of [[70, 20], [20, 20]]) {
    const named = part(x, y, page());
    assert.deepEqual(some(named, "tag", "id", "testId", "role", "within", "path", "disabled"),
      { tag: "button", id: "pay", testId: "pay-now", role: "button", within: "checkout", path: "/shop/checkout", disabled: false });
    assert.equal(named.name.replace(/\s+/g, " "), "Pay now");
    assert.deepEqual(some(named, "left", "top", "width", "height", "windowWidth", "windowHeight"),
      { left: 10 / WIDE, top: 10 / HIGH, width: 100 / WIDE, height: 30 / HIGH, windowWidth: WIDE, windowHeight: HIGH });
  }
});

test("a link is a link", () => {
  assert.deepEqual(some(part(20, 20, h("a", { href: "/elsewhere", box: [0, 0, 60, 30] }, "Terms")), "tag", "role", "name"), { tag: "a", role: "link", name: "Terms" });
});

test("a disabled button is named, also when it lets the pointer through", () => {
  assert.deepEqual(some(part(20, 20, h("button", { disabled: "", box: [0, 0, 60, 30] }, "Refund")), "name", "disabled"), { name: "Refund", disabled: true });
  const through = h("main", { box: [0, 0, 800, 100] }, h("button", { disabled: "", style: { pointerEvents: "none" }, box: [0, 0, 60, 30] }, "Send again"));
  assert.deepEqual(some(part(20, 20, through), "tag", "name", "disabled"), { tag: "button", name: "Send again", disabled: true });
});

test("a hidden disabled button is not named", () => {
  const page = h("main", { id: "all", box: [0, 0, 800, 100] }, h("button", { disabled: "", style: { pointerEvents: "none", visibility: "hidden" }, box: [0, 0, 60, 30] }, "Old"));
  assert.equal(part(20, 20, page).id, "all");
});

test("a list item knows its place", () => {
  const list = h("ul", { id: "list", box: [0, 0, 200, 90] }, h("li", { box: [0, 0, 200, 30] }, "Apples"), h("li", { box: [0, 30, 200, 30] }, "Pears"),
    h("li", { box: [0, 60, 200, 30] }, h("span", { box: [0, 60, 50, 30] }, "Plums")));
  assert.deepEqual(some(part(10, 70, list), "name", "item", "items", "within"), { name: "Plums", item: 3, items: 3, within: "list" });
});

test("a part in an open shadow root and one in a frame of the same origin are named, and the box stands in the window", () => {
  const shadow = rootOf(h("button", { id: "shadowed", box: [0, 0, 60, 30] }, "In the shadow"));
  assert.equal(part(10, 10, h("x-box", { shadow, box: [0, 0, 60, 30] })).name, "In the shadow");
  const frame = rootOf(h("button", { id: "inner", box: [10, 10, 60, 20] }, "In the frame"));
  const named = part(120, 120, h("iframe", { frame, box: [100, 100, 300, 60] }));
  assert.equal(named.name, "In the frame");
  assert.equal(Math.round(named.left * WIDE), 113);
  assert.equal(Math.round(named.top * HIGH), 113);
});

test("a frame of another origin is named as the frame", () => {
  assert.equal(part(120, 120, h("iframe", { id: "ad", frame: "other origin", box: [100, 100, 300, 60] })).id, "ad");
});

test("what a person typed never leaves the page", () => {
  const box = [0, 0, 100, 30];
  const label = (text) => [h("label", {}, text, h("input", { typed: TYPED }))];
  const fields = [
    ["Password", "", h("input", { type: "password", labels: label("Password"), typed: TYPED, box })],
    ["Card number", "textbox", h("input", { type: "text", labels: label("Card number"), typed: TYPED, box })],
    ["Note", "textbox", h("textarea", { "aria-label": "Note", typed: TYPED, box })],
    ["", "", h("div", { contenteditable: "true", typed: TYPED, box })],
  ];
  for (const [name, role, field] of fields) {
    const answer = raw(10, 10, field);
    assert.ok(!answer.includes(TYPED), answer);
    assert.deepEqual(some(JSON.parse(answer), "name", "role"), { name, role });
  }
  const around = h("section", { box }, "Your card ", h("textarea", { typed: TYPED }), h("div", { contenteditable: "true", typed: TYPED }));
  assert.equal(part(10, 10, around).name.trim(), "Your card");
});

test("a word in two colours stays one word, so a secret in it is still seen as one", () => {
  assert.equal(part(10, 10, h("p", { box: [0, 0, 300, 30] }, "abc-", h("b", {}, "def"), "-ghi")).name, "abc-def-ghi");
});

test("a point beside the page names nothing", () => {
  assert.equal(raw(1600, 10, h("p", { box: [0, 0, 300, 30] }, "Text")), "null");
});

test("a number names the parts in view in the page's order, and counts round", () => {
  const page = () => h("main", { box: [0, 0, 800, 900] },
    h("h1", { box: [0, 0, 300, 30] }, "Shop"),
    h("button", { style: { visibility: "hidden" }, box: [0, 40, 60, 30] }, "Hidden"),
    h("label", { box: [0, 80, 60, 30] }, "Name"),
    h("input", { "aria-label": "Name", typed: TYPED, box: [100, 80, 60, 30] }),
    h("button", { disabled: "", style: { pointerEvents: "none" }, box: [0, 120, 60, 30] }, "Send"),
    h("button", { box: [0, 160, 60, 30] }, "Under"), h("div", { box: [0, 155, 200, 40] }, "A window above it"),
    h("a", { href: "/more", box: [0, 880, 60, 60] }, "More"),
    h("button", { box: [0, 1000, 60, 30] }, "Below the view"));
  const names = [0, 1, 2, 3, 4, -1].map((n) => JSON.parse(run(`0, 0, ${n}`, "", page())).name);
  assert.deepEqual(names, ["Shop", "Name", "Send", "More", "Shop", "More"]);
  assert.equal(run("0, 0, 0", "", h("p", { box: [0, 0, 300, 30] }, "Only words")), "null");
});

test("another address of the page is another view, and only a number of it leaves the page", () => {
  const view = (hash) => JSON.parse(run("0.01, 0.01", hash, h("p", { box: [0, 0, 300, 30] }, "Text")));
  assert.equal(view("#/cart").view, view("#/cart").view);
  assert.notEqual(view("#/cart").view, view("#/pay").view);
  assert.equal(typeof view("#/cart").view, "number");
  assert.ok(!JSON.stringify(view("#/cart")).includes("cart"));
});

test("a marked part is found again by its id or test id where it stands now, and only when no other part has them", () => {
  const again = (mark, ...elements) => JSON.parse(run(`0.05, 0.05, ${JSON.stringify(mark)}`, "", ...elements));
  const row = (top, name) => h("button", { "data-testid": "row", box: [0, top, 60, 30] }, name);
  const moved = [h("p", { box: [0, 20, 300, 60] }, "Where it stood"), h("button", { id: "pay", "data-testid": "pay-now", box: [0, 300, 60, 30] }, "Pay")];
  assert.equal(again({ id: "pay", testId: "pay-now" }, ...moved).name, "Pay");
  assert.equal(again({ id: "pay", testId: "" }, ...moved).tag, "p");
  assert.equal(again({ id: "", testId: "row" }, row(20, "One"), row(300, "Two")).name, "One");
  assert.equal(again({ id: "", testId: "row" }, h("p", { box: [0, 20, 300, 60] }, "Text"), row(300, "Two")).name, "Two");
  assert.equal(again({ id: "far", testId: "" }, moved[0], h("button", { id: "far", box: [0, 2000, 60, 30] }, "Out of view")).tag, "p");
});
