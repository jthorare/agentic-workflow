// Runs the remote page's script (Aw.Sindri.Host/Remote/App/app.js) against a small stand-in document and canned answers. innerHTML and its relatives
// throw here, and the stand-in keeps text as text, so markup in a title can only come out as the characters it is.
import { readFileSync } from 'node:fs';
import vm from 'node:vm';
import assert from 'node:assert/strict';

const dir = new URL('../../src/Sindri/Aw.Sindri.Host/Remote/App/', import.meta.url);
const script = readFileSync(new URL('app.js', dir), 'utf8');
const html = readFileSync(new URL('index.html', dir), 'utf8');

class Node {
  constructor(tag) {
    Object.assign(this, { tag, kids: [], text: '', className: '', hidden: false, attributes: {}, on: {} });
    this.classList = { toggle: (name, on) => { this.stale = name === 'stale' ? on : this.stale; } };
    for (const name of ['innerHTML', 'outerHTML']) {
      Object.defineProperty(this, name, { set() { throw new Error(`${name} was set`); } });
    }
  }
  insertAdjacentHTML() { throw new Error('insertAdjacentHTML was called'); }
  get textContent() { return this.text + this.kids.map((k) => k.textContent).join(''); }
  set textContent(value) { this.text = String(value); this.kids = []; }
  append(...kids) { this.kids.push(...kids); }
  replaceChildren(...kids) { this.kids = kids; this.text = ''; }
  setAttribute(name, value) { this.attributes[name] = value; }
  removeAttribute(name) { delete this.attributes[name]; }
  addEventListener(name, run) { this.on[name] = run; }
  focus() {}
  all(tag) { return this.kids.flatMap((k) => [...(k.tag === tag ? [k] : []), ...k.all(tag)]); }
}

const title = '<img src=x onerror=alert(1)>';
const pr = (number, url, radar) => ({ pr: `o/r#${number}`, url, draft: false, review: null, ci: 'fail', conflict: null, radar });
const board = {
  board: { id: 'brd_1', name: 'Sprint', columns: ['To Do', 'In Progress'] },
  cards: [{ card: { id: 'c1', column: 'In Progress', title, handsOff: false }, pr: pr(1, 'javascript:alert(1)', null) }],
  prOnly: [{ column: 'To Do', pr: { ...pr(2, 'https://github.com/o/r/pull/2', 'stale_idle'), title: 'Old one' } }],
  leftBehind: 1,
};

async function page() {
  const ids = new Map([...html.matchAll(/<(\w+)[^>]*\bid="(\w+)"([^>]*)>/g)].map(([, tag, id, rest]) => [id, Object.assign(new Node(tag), { hidden: /\shidden\b/.test(rest) })]));
  const state = { answer: 200, ticks: [], stored: new Map([[`sindri.device.${'a'.repeat(32)}`, 'credential']]) };
  const answers = {
    '/app/ready': { service: 'sindri-remote', installId: 'a'.repeat(32) },
    '/app/session': { name: 'phone' },
    '/sindri/boards': { boards: [board.board] },
    '/sindri/boards/brd_1': { board },
  };
  const context = {
    document: { getElementById: (id) => ids.get(id), createElement: (tag) => new Node(tag), addEventListener: () => {}, visibilityState: 'visible' },
    localStorage: { getItem: (k) => state.stored.get(k) ?? null, setItem: (k, v) => state.stored.set(k, v), removeItem: (k) => state.stored.delete(k) },
    fetch: async (path) => {
      if (state.answer === 0) { throw new Error('no answer'); }
      const status = path === '/app/ready' ? 200 : await state.answer;
      return { ok: status === 200, status, json: async () => (status === 200 ? answers[path] : { title: 'SND-REMOTE-001' }) };
    },
    AbortSignal: { timeout: () => undefined },
    setInterval: (run) => { state.ticks.push(run); return 1; },
    clearInterval: () => {},
    setTimeout: () => 1,
  };
  const settle = () => new Promise((done) => setImmediate(done));
  vm.runInNewContext(script, context);
  await settle();
  return { byId: (id) => ids.get(id), state, tick: async () => { state.ticks.at(-1)(); await settle(); } };
}

const tests = {
  'markup in a card title is shown as text': async () => {
    const { byId } = await page();
    assert.equal(byId('cards').all('b')[0].textContent, title);
    assert.equal(byId('cards').all('img').length, 0);
  },
  'only an https address becomes a link': async () => {
    const { byId } = await page();
    assert.equal(byId('cards').all('a').length, 0);
    byId('columns').kids.at(-1).on.click();
    assert.deepEqual(byId('cards').all('a').map((a) => a.href), ['https://github.com/o/r/pull/2']);
    assert.equal(byId('cards').all('span')[0].textContent, 'To Do');
  },
  'with no answer the board is dimmed, takes no taps and says why': async () => {
    const { byId, state, tick } = await page();
    state.answer = 0;
    await tick();
    assert.equal(byId('board').stale, true);
    assert.equal(byId('board').attributes.inert, '');
    assert.match(byId('banner').textContent, /Not connected/);
    state.answer = 200;
    await tick();
    assert.equal(byId('board').stale, false);
    assert.equal(byId('banner').textContent, '');
  },
  'a slow poll can time out after the next tick and recover': async () => {
    const { byId, state, tick } = await page();
    let timeout;
    state.answer = new Promise((_, reject) => { timeout = reject; });
    await tick();
    state.answer = 200;
    await tick();
    timeout(new Error('tunnel timed out'));
    await new Promise((done) => setImmediate(done));
    assert.equal(byId('board').stale, true);
    assert.equal(byId('board').attributes.inert, '');
    assert.match(byId('banner').textContent, /Not connected/);
    await tick();
    assert.equal(byId('board').stale, false);
    assert.equal(byId('banner').textContent, '');
  },
  'a refused credential is forgotten and nothing of the board stays': async () => {
    const { byId, state, tick } = await page();
    state.answer = 401;
    await tick();
    assert.equal(state.stored.size, 0);
    assert.equal(byId('pair').hidden, false);
    assert.equal(byId('board').hidden, true);
    assert.equal(byId('cards').kids.length, 0);
    assert.match(byId('why').textContent, /access ended/);
  },
  'the page holds no inline script or style and loads nothing from elsewhere': async () => {
    assert.doesNotMatch(html, /<script(?![^>]*src="\/app\/)|<style|\son\w+=|\sstyle=|https?:\/\//);
    assert.doesNotMatch(script, /innerHTML|outerHTML|insertAdjacentHTML|document\.write|\beval\(|new Function/);
  },
};

let failed = 0;
for (const [name, run] of Object.entries(tests)) {
  try {
    await run();
    console.log(`PASS ${name}`);
  } catch (error) {
    failed += 1;
    console.log(`FAIL ${name}\n${error.message}`);
  }
}
console.log(`${Object.keys(tests).length - failed} passed, ${failed} failed`);
process.exit(failed === 0 ? 0 : 1);
