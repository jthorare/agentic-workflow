// Runs the remote page's scripts (Aw.Sindri.Host/Remote/App/terminal.js and app.js) against a small stand-in document and canned answers. innerHTML and its relatives
// throw here, and the stand-in keeps text as text, so markup in a title can only come out as the characters it is.
import { readFileSync } from 'node:fs';
import vm from 'node:vm';
import assert from 'node:assert/strict';

const dir = new URL('../../src/Sindri/Aw.Sindri.Host/Remote/App/', import.meta.url);
const html = readFileSync(new URL('index.html', dir), 'utf8');
const script = ['terminal.js', 'app.js'].filter((name) => html.includes(`/app/${name}`)).map((name) => readFileSync(new URL(name, dir), 'utf8')).join('\n');

class Node {
  constructor(tag) {
    Object.assign(this, { tag, kids: [], text: '', className: '', hidden: false, disabled: false, style: {}, attributes: {}, on: {} });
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
const session = (id, over) => ({ ref: `claude-code/${id}`, provider: 'claude-code', providerLabel: 'Claude Code', id, state: 'running', asking: null, repo: 'shop', lane: null, title: `Session ${id}`, ...over });
const frame = (rows, over) => ({ t: 'frame', seq: 1, rows, cursor: { x: 0, y: 0 }, w: 80, h: rows.length, alt: 0, inMode: 0, dead: 0, back: 0, hist: 0, ...over });
const settle = async () => { for (let i = 0; i < 5; i += 1) { await new Promise((done) => setImmediate(done)); } };

// The page on a clock that only moves when a test says so. `state` is what the computer at the far end does:
// answer (0: refuses at once, else the status of a read), hangs (no answer until the page's own limit), delay (ms per request), install (who answers).
async function page(over = {}) {
  const ids = new Map([...html.matchAll(/<(\w+)[^>]*\bid="(\w+)"([^>]*)>/g)].map(([, tag, id, rest]) => [id, Object.assign(new Node(tag), { hidden: /\shidden\b/.test(rest) })]));
  const state = { answer: 200, ready: 200, hangs: false, delay: 0, install: home, board, sessions: [session('s1')], sockets: [], tickets: 0, sent: [], stored: new Map([[`sindri.device.${home}`, 'credential']]), ...over };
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
    '/sindri/sessions': { sessions: state.sessions },
    '/app/ticket': { ticket: `t${state.tickets}` },
    '/app/pair': { token: 'fresh', name: 'phone' },
    '/sindri/boards': { boards: [state.board.board, ...(state.more ?? [])] },
    '/sindri/boards/brd_1': { board: state.board },
  });
  const reply = (path, init) => {
    if (path === '/app/ticket') { state.tickets += 1; }
    if (path.endsWith('/terminal')) { return { ok: false, status: state.pane ? 409 : 400, json: async () => ({ title: state.pane ?? 'SND-API-001' }) }; }
    if (state.answer === 0) { throw new Error('no answer'); }
    const status = path === '/app/ready' ? state.ready : path === '/app/pair' ? 200 : state.answer;
    const refused = state.problem ?? { title: status === 503 ? 'SND-REMOTE-004' : 'SND-REMOTE-001' };
    state.onReply?.(path, init);
    return { ok: status === 200, status, json: async () => (status === 200 ? answers()[path] : refused) };
  };
  const document = { getElementById: (id) => ids.get(id), createElement: (tag) => new Node(tag), addEventListener: (name, run) => { const before = document[name]; document[name] = () => { before?.(); run(); }; }, visibilityState: 'visible' };
  class WebSocket {
    constructor(url, protocols) { Object.assign(this, { url, protocols, readyState: 0, said: [], to: state.install }); state.sockets.push(this); }
    send(text) { if (this.readyState !== 1) { throw new Error('the socket is not open'); } this.said.push(JSON.parse(text)); }
    close() { this.readyState = 3; }
    async open() { this.readyState = 1; this.onopen?.({}); await settle(); }
    async say(message) { this.onmessage?.({ data: JSON.stringify(message) }); await settle(); }
    async drop(code = 1006) { this.readyState = 3; this.onclose?.({ code }); await settle(); }
    keys() { return this.said.filter((m) => m.t === 'key').map((m) => m.key); }
  }
  const context = {
    WebSocket,
    window: {},
    location: { protocol: 'http:', host: '127.0.0.1:7000' },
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
    clearTimeout: (timer) => { timers = timers.filter((t) => t !== timer); },
  };
  vm.runInNewContext(script, context);
  await settle();
  const byId = (id) => ids.get(id);
  const pair = async (code) => {
    byId('pair').elements = { code: { value: code }, name: { value: '' } };
    byId('pair').on.submit({ preventDefault() {} });
    await settle();
  };
  const key = (name) => byId('keys').all('button').find((b) => b.textContent === name);
  const look = async (state) => { document.visibilityState = state; document.visibilitychange(); await settle(); };
  const list = async () => { byId('tabSessions').on.click(); await settle(); };
  // Opens the first session's terminal and brings its socket to a first picture.
  const watch = async (rows = ['$ ready']) => {
    await list();
    byId('rows').all('button')[0].on.click();
    await settle();
    const socket = state.sockets.at(-1);
    await socket.open();
    await socket.say({ t: 'ready', v: 1 });
    await socket.say(frame(rows));
    return socket;
  };
  return { byId, state, advance, key, look, list, watch, pair, tick: () => advance(5000), saysOld: () => byId('board').stale === true && byId('board').attributes.inert === '' };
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
  'a computer that has not read its agents yet gets a calm line, and the next read clears it': async () => {
    const { byId, state, list, tick } = await page();
    await list();
    state.answer = 503;
    state.problem = { title: 'SND-SESSION-002', detail: 'the agent list is not read yet' };
    await tick();
    assert.match(byId('banner').textContent, /^Reading the agent list…/);
    assert.equal(byId('rows').all('b').length, 1);
    state.answer = 200;
    await tick();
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
  'the sessions list shows what each one is doing, as text': async () => {
    const { byId, state, list, tick } = await page({ sessions: [session('s1', { title }), session('s2', { title: null, state: 'asking' })] });
    await list();
    assert.equal(byId('board').hidden, true);
    assert.equal(byId('sessions').hidden, false);
    assert.deepEqual(byId('rows').all('b').map((b) => b.textContent), [title, 'Claude Code']);
    assert.match(byId('rows').kids[1].textContent, /needs you/);
    state.sessions = [];
    await tick();
    assert.match(byId('none').textContent, /No agent session/);
  },
  'a terminal opens with a ticket, and the credential is in no address and no message': async () => {
    const { state, watch } = await page();
    const socket = await watch();
    assert.equal(socket.url, 'ws://127.0.0.1:7000/sindri/sessions/claude-code/s1/terminal');
    assert.deepEqual([...socket.protocols], ['sindri', 'sindri.ticket.t1']);
    assert.equal(socket.said[0].t, 'hello');
    assert.doesNotMatch(JSON.stringify([socket.url, socket.said, state.sent.map((s) => s.path)]), /credential/);
  },
  'the terminal draws text and colours, and drops every other sequence': async () => {
    const { byId, watch } = await page();
    const esc = '\u001b';
    await watch([`${esc}[1;31mred${esc}[0m ${title}`, `a${esc}]8;;https://evil.example${esc}\\link${esc}]8;;${esc}\\ b${esc}[2Jc${esc}[3Cd\u202e`, `${esc}[38;2;1;2;3mrgb`]);
    const lines = byId('screen').kids.map((l) => l.textContent);
    assert.deepEqual(lines, [`red ${title}`, 'alink bc   d', 'rgb']);
    assert.equal(byId('screen').all('a').length + byId('screen').all('img').length, 0);
    const spans = byId('screen').all('span');
    assert.ok(spans.some((s) => s.textContent.endsWith('ed') && s.style.color && s.style.fontWeight === 'bold'));
    assert.equal(spans.at(-1).style.color, 'rgb(1,2,3)');
  },
  'a colour left open at the end of a line goes on in the next, also when only that one changes': async () => {
    const { byId, watch } = await page();
    const socket = await watch(['x', '\u001b[31mone', 'two']);
    await socket.say(frame(['x', '\u001b[32mone', 'two']));
    const [one, two] = [byId('screen').kids[1].all('span')[0], byId('screen').kids[2].all('span')[0]];
    assert.equal(one.style.color, two.style.color);
  },
  'a key pressed twice quickly goes out twice and in order': async () => {
    const { key, watch } = await page();
    const socket = await watch();
    for (const name of ['Esc', 'Tab', '↑', '↑', 'Ctrl-C']) { key(name).on.click(); }
    assert.deepEqual(socket.keys(), ['Escape', 'Tab', 'Up', 'Up', 'C-c']);
  },
  'the page offers no Enter and no text, and never sends a size or a paste': async () => {
    const { byId, watch } = await page();
    const socket = await watch();
    for (const button of byId('keys').all('button')) { button.on.click(); }
    assert.deepEqual([...new Set(socket.keys())].sort(), ['C-c', 'Down', 'Escape', 'Left', 'Right', 'Tab', 'Up']);
    assert.ok(socket.said.every((m) => ['hello', 'key', 'scroll'].includes(m.t) && m.text === undefined));
    assert.equal(byId('terminal').all('input').length, 0);
  },
  'in the background no key goes out, and the computer is told that nobody looks': async () => {
    const { key, look, watch } = await page();
    const socket = await watch();
    await look('hidden');
    key('Esc').on.click();
    assert.deepEqual(socket.keys(), []);
    assert.deepEqual(socket.said.at(-1), { t: 'attention', state: 'hidden' });
    await look('visible');
    key('Esc').on.click();
    assert.deepEqual(socket.keys(), ['Escape']);
  },
  'after a drop the picture is dimmed, no key is kept, and it dials again with a new ticket': async () => {
    const { byId, state, advance, key, watch } = await page();
    const socket = await watch();
    await socket.drop();
    assert.equal(byId('screen').stale, true);
    assert.equal(key('Esc').disabled, true);
    key('Esc').on.click();
    await advance(1000);
    const next = state.sockets.at(-1);
    assert.notEqual(next, socket);
    assert.deepEqual([...next.protocols], ['sindri', 'sindri.ticket.t2']);
    await next.open();
    await next.say({ t: 'ready', v: 1 });
    await next.say(frame(['back']));
    assert.equal(byId('screen').stale, false);
    assert.deepEqual([...socket.keys(), ...next.keys()], []);
  },
  'a terminal that goes silent is not shown as live': async () => {
    const { byId, state, advance, watch } = await page();
    const socket = await watch();
    for (let i = 0; i < 3; i += 1) { await advance(15000); await socket.say({ t: 'ping' }); }
    assert.equal(byId('screen').stale, false);
    assert.equal(socket.said.filter((m) => m.t === 'pong').length, 3);
    state.hangs = true;
    await advance(21000);
    assert.equal(byId('screen').stale, true);
  },
  'a terminal that can not be shown says why and waits for Retry': async () => {
    for (const [code, says] of [[4015, /no terminal/], [4016, /gone/], [4019, /as many terminals/]]) {
      const { byId, state, advance, watch } = await page();
      await (await watch()).drop(code);
      assert.match(byId('status').textContent, says);
      await advance(60000);
      assert.equal(state.sockets.length, 1);
      byId('retry').on.click();
      await settle();
      assert.equal(state.sockets.length, 2);
    }
  },
  'a refusal before the socket opens, which a browser hides, is asked for': async () => {
    const { byId, state, advance, list } = await page({ pane: 'SND-AGENT-015' });
    await list();
    byId('rows').all('button')[0].on.click();
    await settle();
    await state.sockets[0].drop();
    assert.match(byId('status').textContent, /no terminal/);
    await advance(60000);
    assert.equal(state.sockets.length, 1);
  },
  'after a revoke nothing of the terminal stays': async () => {
    const { byId, state, advance, watch } = await page();
    const socket = await watch(['secret']);
    state.answer = 401;
    await socket.drop();
    await advance(1000);
    assert.equal(byId('terminal').hidden, true);
    assert.equal(byId('screen').textContent + byId('whose').textContent + byId('rows').textContent, '');
    assert.equal(byId('pair').hidden, false);
    assert.equal(state.stored.size, 0);
    await advance(60000);
    assert.equal(state.sockets.length, 1);
  },
  'a terminal does not follow the tunnel to another computer': async () => {
    const { byId, state, advance, watch } = await page();
    const socket = await watch(['secret']);
    state.install = other;
    await socket.drop();
    await advance(20000);
    assert.equal(state.sockets.filter((s) => s.to === other).length, 0);
    assert.equal(state.sent.filter((s) => s.to === other && s.credential).length, 0);
    assert.equal(byId('screen').textContent, '');
    assert.equal(state.stored.size, 1);
  },
  'leaving the terminal closes it for good': async () => {
    const { byId, state, advance, watch } = await page();
    const socket = await watch();
    byId('back').on.click();
    assert.equal(socket.readyState, 3);
    await socket.drop();
    await advance(30000);
    assert.equal(state.sockets.length, 1);
    assert.equal(byId('sessions').hidden, false);
  },
  'a list read that hangs dims the list only, and the terminal goes on': async () => {
    const { byId, state, advance, key, watch } = await page();
    const socket = await watch();
    state.hangs = true;
    await advance(14000);
    assert.equal(byId('sessions').stale, true);
    assert.equal(byId('screen').stale, false);
    assert.equal(byId('banner').textContent, '');
    key('Esc').on.click();
    assert.deepEqual(socket.keys(), ['Escape']);
    assert.equal(state.sockets.length, 1);
    byId('back').on.click();
    assert.match(byId('banner').textContent, /Connecting/);
    state.hangs = false;
    await advance(14000);
    assert.equal(byId('sessions').stale, false);
    assert.equal(byId('banner').textContent, '');
  },
  'a quiet terminal outlives a list read that gets no answer, and without a ping its own watchdog ends it': async () => {
    const { byId, state, advance, watch } = await page();
    const socket = await watch();
    await advance(4000);
    await socket.say({ t: 'ping' });
    state.hangs = true;
    await advance(10000);
    assert.equal(byId('sessions').stale, true);
    assert.equal(byId('screen').stale, false);
    await advance(5000);
    await socket.say({ t: 'ping' });
    await advance(19000);
    assert.equal(byId('screen').stale, false);
    assert.equal(socket.readyState, 1);
    await advance(2000);
    assert.equal(byId('screen').stale, true);
    assert.equal(socket.readyState, 3);
  },
  'remote access that goes off ends the terminal and says so': async () => {
    const { byId, state, tick, watch } = await page();
    await watch();
    state.ready = 503;
    await tick();
    assert.equal(byId('screen').stale, true);
    assert.match(byId('banner').textContent, /Remote access is off/);
  },
  'a program that ended while it filled the screen still says that it ended': async () => {
    const { byId, key, watch } = await page();
    const socket = await watch();
    await socket.say(frame(['vim'], { alt: 1, dead: 1 }));
    key('Older').on.click();
    assert.match(byId('status').textContent, /has ended/);
  },
  'two quick taps on Older go back twice as far': async () => {
    const { key, watch } = await page();
    const socket = await watch();
    await socket.say(frame(['$'], { hist: 50 }));
    key('Older').on.click();
    key('Older').on.click();
    key('Older').on.click();
    assert.deepEqual(socket.said.filter((m) => m.t === 'scroll').map((m) => m.back), [20, 40, 50]);
  },
  'a program that fills the screen has no older lines, and Older says so': async () => {
    const { byId, key, watch } = await page();
    const socket = await watch();
    await socket.say(frame(['vim'], { alt: 1, hist: 50 }));
    assert.equal(byId('status').textContent, '');
    key('Older').on.click();
    await socket.say(frame(['vim'], { alt: 1, hist: 50 }));
    assert.equal(byId('status').textContent, 'This program fills the screen. Scroll it on the computer.');
    assert.equal(socket.said.filter((m) => m.t === 'scroll').length, 0);
    await socket.say(frame(['$'], { hist: 50 }));
    assert.equal(byId('status').textContent, '');
    key('Older').on.click();
    assert.deepEqual(socket.said.at(-1), { t: 'scroll', back: 20 });
  },
  'every id is there once, and an open terminal says whose it is': async () => {
    const all = [...html.matchAll(/\bid="(\w+)"/g)].map(([, id]) => id);
    assert.deepEqual(all.filter((id, at) => all.indexOf(id) !== at), []);
    const { byId, watch } = await page();
    await watch();
    assert.equal(byId('whose').textContent, 'Session s1');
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
