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
  reset() { this.resets = (this.resets ?? 0) + 1; }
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

const home = 'a'.repeat(32);
const other = 'b'.repeat(32);
const settle = async () => { for (let i = 0; i < 5; i += 1) { await new Promise((done) => setImmediate(done)); } };

// The page on a clock that only moves when a test says so. `state` is what the computer at the far end does:
// answer (0: refuses at once, else the status of a read), hangs (no answer until the page's own limit), delay (ms per request), install (who answers).
async function page(over = {}) {
  const ids = new Map([...html.matchAll(/<(\w+)[^>]*\bid="(\w+)"([^>]*)>/g)].map(([, tag, id, rest]) => [id, Object.assign(new Node(tag), { hidden: /\shidden\b/.test(rest) })]));
  const state = { answer: 200, ready: 200, hangs: false, delay: 0, install: home, board, sent: [], stored: new Map([[`sindri.device.${home}`, 'credential']]), ...over };
  let now = Date.UTC(2026, 0, 1);
  let timers = [];
  const later = (ms, run, repeat) => { const timer = { at: now + ms, run, ms, repeat }; timers.push(timer); return timer; };
  const advance = async (ms) => {
    const end = now + ms;
    await settle();
    for (let next; (next = timers.filter((t) => t.at <= end).sort((x, y) => x.at - y.at)[0]);) {
      now = next.at;
      if (next.repeat) { next.at += next.ms; } else { timers = timers.filter((t) => t !== next); }
      next.run();
      await settle();
    }
    now = end;
  };
  const answers = () => ({
    '/app/ready': { service: 'sindri-remote', installId: state.install },
    '/app/session': { name: 'phone' },
    '/app/pair': { token: 'fresh', name: 'phone' },
    '/sindri/boards': { boards: [state.board.board, ...(state.more ?? [])] },
    '/sindri/boards/brd_1': { board: state.board },
  });
  const reply = (path, init) => {
    if (state.answer === 0) { throw new Error('no answer'); }
    const status = path === '/app/ready' ? state.ready : path === '/app/pair' ? 200 : state.answer;
    const refused = { title: status === 503 ? 'SND-REMOTE-004' : 'SND-REMOTE-001' };
    state.onReply?.(path, init);
    return { ok: status === 200, status, json: async () => (status === 200 ? answers()[path] : refused) };
  };
  const document = { getElementById: (id) => ids.get(id), createElement: (tag) => new Node(tag), addEventListener: (name, run) => { document[name] = run; }, visibilityState: 'visible' };
  const context = {
    document,
    localStorage: { getItem: (k) => state.stored.get(k) ?? null, setItem: (k, v) => state.stored.set(k, v), removeItem: (k) => state.stored.delete(k) },
    fetch: (path, init) => new Promise((done, fail) => {
      state.sent.push({ path, to: state.install, credential: init.headers?.Authorization });
      init.signal?.stops.push(() => fail(Object.assign(new Error('timed out'), { name: 'TimeoutError' })));
      if (state.hangs) { return; }
      const answer = () => { try { done(reply(path, init)); } catch (error) { fail(error); } };
      if (state.delay) { later(state.delay, answer); } else { answer(); }
    }),
    AbortSignal: { timeout: (ms) => { const signal = { stops: [] }; later(ms, () => signal.stops.forEach((stop) => stop())); return signal; } },
    Date: class extends Date { constructor(...args) { super(...(args.length ? args : [now])); } static now() { return now; } },
    setInterval: (run, ms) => later(ms, run, true),
    clearInterval: (timer) => { timers = timers.filter((t) => t !== timer); },
    setTimeout: (run, ms) => later(ms, run),
  };
  vm.runInNewContext(script, context);
  await settle();
  const byId = (id) => ids.get(id);
  const pair = async (code) => {
    byId('pair').elements = { code: { value: code }, name: { value: '' } };
    byId('pair').on.submit({ preventDefault() {} });
    await settle();
  };
  return { byId, state, advance, pair, tick: () => advance(5000), saysOld: () => byId('board').stale === true && byId('board').attributes.inert === '' };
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
  'a connection that hangs dims the board and says why, and it recovers': async () => {
    const { byId, state, advance, saysOld } = await page();
    state.hangs = true;
    await advance(14000);
    assert.ok(saysOld());
    assert.match(byId('banner').textContent, /Not connected.*from/);
    await advance(60000);
    assert.ok(saysOld());
    state.hangs = false;
    await advance(14000);
    assert.ok(!saysOld());
    assert.equal(byId('banner').textContent, '');
  },
  'a read that takes longer than a tick still shows': async () => {
    const { byId, advance } = await page({ delay: 2000 });
    await advance(8500);
    assert.equal(byId('board').hidden, false);
    assert.equal(byId('cards').all('b').length, 1);
  },
  'a read that drags on past fifteen seconds marks the board as old': async () => {
    const { state, advance, saysOld } = await page();
    state.delay = 7000;
    await advance(21000);
    assert.ok(saysOld());
  },
  'the page asks who answers before every read': async () => {
    const { state, tick } = await page();
    state.sent = [];
    await tick();
    assert.equal(state.sent[0].path, '/app/ready');
    assert.equal(state.sent[0].credential, undefined);
  },
  'another computer on the same address gets no credential and costs no pairing': async () => {
    const { byId, state, tick } = await page();
    Object.assign(state, { install: other, answer: 401 });
    await tick();
    assert.equal(state.sent.filter((s) => s.to === other && s.credential).length, 0);
    assert.equal(state.stored.get(`sindri.device.${home}`), 'credential');
    assert.equal(byId('board').hidden, true);
    assert.equal(byId('cards').kids.length, 0);
    assert.equal(byId('pair').hidden, false);
    assert.match(byId('why').textContent, /different computer/);
    Object.assign(state, { install: home, answer: 200 });
    await tick();
    assert.equal(byId('board').hidden, false);
    assert.equal(byId('pair').hidden, true);
  },
  'a refusal from a computer that changed in the middle of a read costs no pairing': async () => {
    const { state, tick } = await page();
    state.onReply = (path) => { if (path === '/app/ready') { Object.assign(state, { install: other, answer: 401 }); } };
    await tick();
    assert.equal(state.stored.get(`sindri.device.${home}`), 'credential');
  },
  'a late refusal does not forget what another tab just paired': async () => {
    const { state, tick } = await page();
    state.answer = 401;
    state.onReply = (path) => { if (path === '/app/session') { state.stored.set(`sindri.device.${home}`, 'newer'); } };
    await tick();
    assert.equal(state.stored.get(`sindri.device.${home}`), 'newer');
  },
  'remote access that is off when the page opens is tried again': async () => {
    const { byId, state, tick } = await page({ ready: 503 });
    assert.match(byId('banner').textContent, /Remote access is off/);
    state.ready = 200;
    await tick();
    assert.equal(byId('board').hidden, false);
    assert.equal(byId('banner').textContent, '');
  },
  'GitHub data that is old, or that was never read, says so': async () => {
    const github = (over) => ({ ...board, github: { source: 'github', usable: true, lastSync: '2026-01-01T00:00:00Z', lastCode: null, ...over } });
    const { byId, state, tick } = await page({ board: github({}) });
    assert.equal(byId('source').textContent, '');
    for (const [answer, says] of [[github({ lastCode: 'SND-INDEX-401' }), /isn't syncing \(SND-INDEX-401\)/], [github({ usable: false, lastSync: null }), /hasn't synced yet/], [{ ...board, github: null }, /isn't connected/]]) {
      state.board = answer;
      await tick();
      assert.match(byId('source').textContent, says);
    }
  },
  'after access ended no board or column name stays in the page': async () => {
    const { byId, state, tick } = await page();
    state.answer = 401;
    await tick();
    assert.equal(['boards', 'columns', 'empty', 'source'].map((id) => byId(id).textContent).join(''), '');
  },
  'pairing asks who answers, sends the code once and shows the board': async () => {
    const { byId, state, pair } = await page({ stored: new Map() });
    state.sent = [];
    await Promise.all([pair('ABCD'), pair('ABCD')]);
    assert.equal(state.sent[0].path, '/app/ready');
    assert.equal(state.sent.filter((s) => s.path === '/app/pair').length, 1);
    assert.equal(state.stored.get(`sindri.device.${home}`), 'fresh');
    assert.equal(byId('board').hidden, false);
    assert.equal(byId('send').disabled, false);
  },
  'a code typed for one computer is not sent to another': async () => {
    const { byId, state, pair } = await page({ stored: new Map() });
    state.install = other;
    await pair('ABCD');
    assert.equal(state.sent.filter((s) => s.path === '/app/pair').length, 0);
    assert.match(byId('why').textContent, /different computer/);
    assert.equal(byId('pair').resets, 2);
  },
  'a tap on the open board leaves the PRs left behind': async () => {
    const { byId, advance } = await page({ more: [{ id: 'brd_2', name: 'Other', columns: [] }] });
    byId('columns').kids.at(-1).on.click();
    assert.equal(byId('columns').kids.at(-1).attributes['aria-pressed'], 'true');
    byId('boards').kids[0].on.click();
    await advance(0);
    assert.equal(byId('columns').kids.at(-1).attributes['aria-pressed'], 'false');
    assert.equal(byId('cards').all('b')[0].textContent, title);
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
