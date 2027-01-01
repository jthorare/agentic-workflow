// The page a paired phone's browser shows. Every text that comes from the computer goes in with textContent, never as HTML.
// The device's credential stays in localStorage under the install id the readiness answer names, and goes in a header.
// What was read is shown as live only while the last read worked: otherwise it is dimmed, can't be tapped, and a line says why.
// Each read first asks which Sindri answers: a tunnel to another computer on the same address never gets this one's credential.
(function () {
  'use strict';
  var every = 5000;
  var patience = 8000;
  var oldAfter = 15000;
  var key = null;
  var tab = 'boards';
  var terminal = null;
  var boards = [];
  var shown = null;
  var boardId = null;
  var column = null;
  var radar = false;
  var turn = 0;
  var busy = 0;
  var readAt = {};
  var cut = false;
  var moved = false;
  var drawn = null;
  var listed = null;

  function byId(id) { return document.getElementById(id); }
  function el(tag, cls, text) {
    var node = document.createElement(tag);
    if (cls) { node.className = cls; }
    if (text !== undefined) { node.textContent = text; }
    return node;
  }
  function banner(text) {
    cut = false;
    if (byId('banner').textContent !== text) { byId('banner').textContent = text; }
  }
  function live(isLive) {
    [byId('board'), byId('sessions')].forEach(function (part) {
      part.classList.toggle('stale', !isLive);
      if (isLive) { part.removeAttribute('inert'); } else { part.setAttribute('inert', ''); }
    });
  }
  function lost(text) { live(false); banner(text); cut = true; }
  // why: an open terminal has its own connection and says itself when that is cut. A read that fails behind it dims the list only
  function old(text) {
    if (terminal.isLive()) { lost(''); return; }
    lost(!readAt[tab] ? text : text + ' What you see is from ' + new Date(readAt[tab]).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' }) + '.');
  }

  function clear() {
    shown = null;
    boards = [];
    boardId = null;
    column = null;
    radar = false;
    drawn = null;
    listed = null;
    readAt = {};
    terminal.close();
    ['board', 'sessions', 'tabs'].forEach(function (id) { byId(id).hidden = true; });
    byId('device').textContent = '';
    ['boards', 'columns', 'empty', 'source', 'cards', 'none', 'rows'].forEach(function (id) { byId(id).replaceChildren(); });
  }

  function unpaired(why) {
    clear();
    byId('pair').hidden = false;
    byId('title').textContent = 'Sindri';
    byId('why').textContent = why;
    banner('');
  }

  // A body makes it a POST.
  async function ask(path, credential, body) {
    var headers = credential ? { 'Authorization': 'Bearer ' + credential } : {};
    if (body) { headers['Content-Type'] = 'application/json'; }
    var answer = await fetch(path, { method: body ? 'POST' : 'GET', body: body && JSON.stringify(body), credentials: 'omit', cache: 'no-store', signal: AbortSignal.timeout(patience), headers: headers });
    if (answer.ok) { return answer.json(); }
    var problem = await answer.json().catch(function () { return null; });
    throw { status: answer.status, code: problem && problem.title, detail: problem && problem.detail };
  }

  // Which Sindri answers, as the key its credential is stored under. The question itself carries no credential.
  async function whoAnswers() {
    var ready = await ask('/app/ready').catch(function (error) {
      if (error && error.name === 'SyntaxError') { return null; }
      throw error;
    });
    if (!ready || ready.service !== 'sindri-remote' || !/^[0-9a-f]{32}$/.test(ready.installId)) { throw { foreign: true }; }
    return 'sindri.device.' + ready.installId;
  }

  // Another computer than the last one: nothing of the last one stays on the page, and its pairing stays stored.
  function meet(answers) {
    if (answers === key) { return false; }
    moved = key !== null;
    clear();
    byId('pair').reset();
    byId('pair').hidden = true;
    key = answers;
    return true;
  }

  function notPaired() { return moved ? 'A different computer answers at this address now, and this device is not paired with it.' : 'This device is not paired.'; }

  function failed(error) {
    if (error && error.foreign) {
      old('Something other than Sindri answers at this address.');
    } else if (error && error.code === 'SND-REMOTE-004') {
      terminal.cut();   // this answer is about every connection of this device, not only the list's
      old('Remote access is off on the computer.');
    } else if (error && error.detail === 'the agent list is not read yet') {
      old('Reading the agent list…');   // why: right after a restart, before the computer's first look at its agents
    } else if (error && error.status) {
      old('The computer answered with an error. Trying again.');
    } else {
      old('Not connected to the computer. Is the ssh tunnel up?');
    }
  }

  // why: the refusal may come from another computer that took the address after the read began, or be about a credential another tab has since replaced.
  // Only the computer the credential belongs to can end it.
  async function refused(mine, credential) {
    var answers = await whoAnswers();
    if (mine !== turn) { return; }
    if (answers !== key || localStorage.getItem(key) !== credential) { lost('Connecting…'); return; }
    localStorage.removeItem(key);
    unpaired('This device\'s access ended: it was removed on the computer, or not used for 30 days. Pair it again.');
  }

  async function read() {
    var mine = ++turn;
    var credential = null;
    busy = mine;
    try {
      var answers = await whoAnswers();
      if (mine !== turn) { return; }
      meet(answers);
      credential = localStorage.getItem(key);
      if (!credential) {
        // why: the form is left alone while it shows, or a code being typed and the last answer about it would go
        if (byId('pair').hidden) { unpaired(notPaired()); } else if (cut) { banner(''); }
        return;
      }

      var device = await ask('/app/session', credential);
      if (tab === 'sessions') {
        var sessions = (await ask('/sindri/sessions', credential)).sessions || [];
        if (mine === turn) { showSessions(sessions); settled(device); }
        return;
      }

      var all = (await ask('/sindri/boards', credential)).boards || [];
      var id = all.some(function (b) { return b.id === boardId; }) ? boardId : all.length ? all[0].id : null;
      var one = id ? await ask('/sindri/boards/' + encodeURIComponent(id), credential) : null;
      if (mine === turn) { showBoard(all, id, one && one.board); settled(device); }
    } catch (error) {
      if (mine !== turn) { return; }
      if (error && error.status === 401 && credential) {
        await refused(mine, credential).catch(function (again) { if (mine === turn) { failed(again); } });
      } else {
        failed(error);
      }
    } finally {
      if (busy === mine) { busy = 0; }
    }
  }

  // The credential for the computer that answers now, or a refusal: another computer never gets it.
  async function credentialNow() {
    if (await whoAnswers() !== key) { throw { moved: true }; }
    var credential = localStorage.getItem(key);
    if (!credential) { throw { status: 401 }; }
    return credential;
  }

  // Which parts of the page show, for a paired device.
  function place() {
    byId('pair').hidden = true;
    byId('tabs').hidden = false;
    byId('board').hidden = tab !== 'boards';
    byId('sessions').hidden = tab !== 'sessions' || terminal.isOpen();
    byId('title').textContent = tab === 'boards' ? 'Boards' : 'Sessions';
    byId('tabBoards').setAttribute('aria-pressed', tab === 'boards' ? 'true' : 'false');
    byId('tabSessions').setAttribute('aria-pressed', tab === 'sessions' ? 'true' : 'false');
  }

  function settled(device) {
    place();
    byId('device').textContent = 'Paired as ' + device.name;
    readAt[tab] = Date.now();
    live(true);
    banner('');
  }

  var states = { running: ['running', 'ok'], asking: ['needs you', 'warn'], idle: ['idle', ''] };

  function showSessions(sessions) {
    var rows = sessions.map(function (s) {
      return { provider: s.provider, id: s.id, name: s.title || (s.lane && s.lane.lane) || s.providerLabel, tags: [states[s.state] || ['state unknown', ''], [s.providerLabel, '']].concat(s.repo ? [[s.repo, '']] : []) };
    });
    var says = JSON.stringify(rows);
    if (says === listed) { return; }
    listed = says;
    byId('none').textContent = rows.length ? '' : 'No agent session is running on the computer.';
    byId('rows').replaceChildren.apply(byId('rows'), rows.map(function (row) {
      var item = el('li');
      var open = el('button');
      open.type = 'button';
      open.append.apply(open, [el('b', '', row.name)].concat(row.tags.map(tag)));
      open.addEventListener('click', function () { terminal.open(row, row.name); place(); });
      item.append(open);
      return item;
    }));
  }

  function turnTo(next) {
    if (tab === next && !terminal.isOpen()) { return; }
    terminal.close();
    tab = next;
    place();
    lost('Loading…');
    read();
  }

  function showBoard(all, id, board) {
    boards = all;
    boardId = id;
    shown = board;
    byId('source').textContent = board ? sourceText(board.github) : '';
    // why: a redraw takes the focus away, so an answer that says the same leaves the screen alone; the sync time changes without anything to redraw
    var says = JSON.stringify([boards, boardId, shown], function (name, value) { return name === 'github' ? undefined : value; });
    if (says !== drawn) { drawn = says; draw(); }
  }

  // why: "usable" stays true when a sync fails after a good one; only the code says that the data is old
  function sourceText(github) {
    if (!github) { return 'GitHub isn\'t connected on the computer, so PRs may be missing.'; }
    if (github.lastCode) { return 'GitHub isn\'t syncing (' + github.lastCode + '). PRs may be out of date.'; }
    return github.usable ? '' : 'GitHub hasn\'t synced yet. PRs may be missing.';
  }

  function pill(text, on, tap) {
    var button = el('button', '', text);
    button.type = 'button';
    button.setAttribute('aria-pressed', on ? 'true' : 'false');
    button.addEventListener('click', tap);
    return button;
  }

  var radarLabels = { ready_merge: ['Ready to merge', 'ok'], review_waiting: ['Review waiting', 'warn'], ci_failing_idle: ['CI failing', 'err'], conflicts_idle: ['Conflicts', 'err'], stale_idle: ['Stale', ''] };
  var checks = { pass: 'ok', fail: 'err' };
  var reviews = { waiting: ['Review requested', 'warn'], changes_requested: ['Changes requested', 'warn'], approved: ['Approved', 'ok'] };

  function prTags(pr) {
    var tags = [];
    if (pr.radar) { tags.push(radarLabels[pr.radar] || [pr.radar, 'warn']); }
    tags.push([pr.pr, '', pr.url]);
    if (pr.draft) { tags.push(['draft', '']); }
    if (pr.ci && pr.ci !== 'none') { tags.push(['checks ' + pr.ci, checks[pr.ci] || '']); }
    if (pr.review && pr.review !== 'none') { tags.push(reviews[pr.review] || [pr.review, '']); }
    if (pr.conflict === true) { tags.push(['conflict', 'err']); }
    return tags;
  }

  function cardsOf(data) {
    var stored = (data.cards || []).map(function (c) {
      var tags = [];
      var run = c.latestRun || {};
      if (c.card.issueKey) { tags.push([c.card.issueKey, '']); }
      if (run.status && run.status !== 'waiting') { tags.push([run.status === 'failed' ? 'run failed' : 'agent ' + run.status, run.status === 'failed' ? 'err' : 'ok']); }
      if (run.waitingQuestion || (c.decisions && c.decisions.length)) { tags.push(['needs you', 'warn']); }
      if (c.pr) { tags = tags.concat(prTags(c.pr)); } else if (c.card.primaryPr) { tags.push([c.card.primaryPr, '']); }
      return { column: c.card.column, title: c.card.title, tags: tags, left: !c.card.handsOff && !!(c.pr && c.pr.radar) };
    });
    var prOnly = (data.prOnly || []).map(function (c) { return { column: c.column, title: c.pr.title, tags: prTags(c.pr), left: !!c.pr.radar }; });
    var sessions = (data.sessionOnly || []).map(function (c) {
      return { column: c.column, title: c.title, tags: [c.issueKey, c.state].filter(Boolean).map(function (t) { return [t, '']; }), left: false };
    });
    return stored.concat(prOnly, sessions);
  }

  function tag(spec) {
    // why: only an https address becomes a link; anything else stays text
    var linked = typeof spec[2] === 'string' && spec[2].indexOf('https://') === 0;
    var node = el(linked ? 'a' : 'span', spec[1] ? 'tag ' + spec[1] : 'tag', spec[0]);
    if (linked) { node.href = spec[2]; node.target = '_blank'; node.rel = 'noreferrer noopener'; }
    return node;
  }

  function draw() {
    var picks = boards.length < 2 ? [] : boards.map(function (b) {
      return pill(b.name, b.id === boardId, function () { boardId = b.id; radar = false; drawn = null; lost('Loading…'); read(); });
    });
    byId('boards').replaceChildren.apply(byId('boards'), picks);
    if (!shown) {
      byId('columns').replaceChildren();
      byId('cards').replaceChildren();
      byId('empty').textContent = 'No board yet. Make one in Sindri on the computer.';
      return;
    }

    var names = shown.board.columns || [];
    if (names.indexOf(column) < 0) { column = names.indexOf('In Progress') >= 0 ? 'In Progress' : names[0] || null; }
    var all = cardsOf(shown);
    var count = shown.leftBehind || 0;
    radar = radar && count > 0;
    var pills = names.map(function (name) {
      var here = all.filter(function (c) { return c.column === name; }).length;
      return pill(name + ' ' + here, !radar && name === column, function () { column = name; radar = false; draw(); });
    });
    if (count > 0) { pills.push(pill('PRs left behind (' + count + ')', radar, function () { radar = !radar; draw(); })); }
    var list = all.filter(function (c) { return radar ? c.left : c.column === column; });
    byId('columns').replaceChildren.apply(byId('columns'), pills);
    byId('empty').textContent = !radar && !list.length ? column + ' is empty' : '';
    byId('cards').replaceChildren.apply(byId('cards'), list.map(function (c) {
      var item = el('li');
      var tags = radar ? [[c.column, '']].concat(c.tags) : c.tags;
      item.append.apply(item, [el('b', '', c.title)].concat(tags.map(tag)));
      return item;
    }));
  }

  // why: a tick never replaces a read that still runs, or on a tunnel that hangs no read would live long enough to fail
  function tick() {
    if (document.visibilityState !== 'visible') { return; }
    if (!busy) { read(); } else if (!cut && readAt[tab] && Date.now() - readAt[tab] > oldAfter) { old('The computer is slow to answer.'); }
  }

  async function pair(code, name) {
    banner('Pairing…');
    if (meet(await whoAnswers())) {
      unpaired(notPaired());
      return;
    }

    var target = key;
    var answer = await fetch('/app/pair', {
      method: 'POST',
      credentials: 'omit',
      cache: 'no-store',
      signal: AbortSignal.timeout(patience),
      headers: { 'Content-Type': 'application/json', 'X-Sindri-Remote': '1' },
      body: JSON.stringify({ code: code, name: name || null })
    });
    var body = await answer.json();
    if (answer.ok) {
      localStorage.setItem(target, body.token);
      byId('pair').reset();
      banner('');
      await read();
    } else {
      banner(body.detail || 'Pairing failed.');
      byId('code').focus();
    }
  }

  byId('pair').addEventListener('submit', function (event) {
    event.preventDefault();
    var send = byId('send');
    if (send.disabled) { return; }
    var form = byId('pair');
    send.disabled = true;
    pair(form.elements.code.value, form.elements.name.value).catch(failed).finally(function () { send.disabled = false; });
  });

  // why: a page that was in the background shows what it read before as old until the next read answers
  document.addEventListener('visibilitychange', function () {
    if (document.visibilityState !== 'visible') { return; }
    if (byId('pair').hidden) { lost('Connecting…'); }
    read();
  });

  terminal = window.sindriTerminal({ ask: ask, credential: credentialNow, read: read });
  byId('tabBoards').addEventListener('click', function () { turnTo('boards'); });
  byId('tabSessions').addEventListener('click', function () { turnTo('sessions'); });
  byId('back').addEventListener('click', function () {
    terminal.close();
    place();
    if (cut) { lost('Connecting…'); tick(); }
  });

  setInterval(tick, every);
  read();
}());
