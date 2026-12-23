// The page a paired phone's browser shows. Every text that comes from the computer goes in with textContent, never as HTML.
// The device's credential stays in localStorage under the install id the readiness answer names, and goes in a header.
// What was read is shown as live only while the last read worked: otherwise it is dimmed, can't be tapped, and a line says why.
(function () {
  'use strict';
  var every = 5000;
  var key = null;
  var boards = [];
  var shown = null;
  var boardId = null;
  var column = null;
  var radar = false;
  var turn = 0;
  var pending = 0;
  var timer = null;
  var drawn = null;

  function byId(id) { return document.getElementById(id); }
  function el(tag, cls, text) {
    var node = document.createElement(tag);
    if (cls) { node.className = cls; }
    if (text !== undefined) { node.textContent = text; }
    return node;
  }
  function banner(text) { byId('banner').textContent = text; }
  function live(isLive) {
    var board = byId('board');
    board.classList.toggle('stale', !isLive);
    if (isLive) { board.removeAttribute('inert'); } else { board.setAttribute('inert', ''); }
  }
  function lost(text) { live(false); banner(text); }

  function unpaired(why) {
    turn++;
    drawn = null;
    byId('board').hidden = true;
    byId('pair').hidden = false;
    byId('title').textContent = 'Sindri';
    byId('device').textContent = '';
    byId('why').textContent = why;
    shown = null;
    boards = [];
    byId('cards').replaceChildren();
    banner('');
  }

  function get(path) {
    var credential = key && localStorage.getItem(key);
    if (!credential) { return Promise.reject({ status: 401 }); }
    return fetch(path, { credentials: 'omit', cache: 'no-store', signal: AbortSignal.timeout(8000), headers: { 'Authorization': 'Bearer ' + credential } }).then(function (answer) {
      if (answer.ok) { return answer.json(); }
      return answer.json().catch(function () { return {}; }).then(function (problem) { return Promise.reject({ status: answer.status, code: problem.title }); });
    });
  }

  function failed(error) {
    if (error && error.status === 401) {
      var had = key && localStorage.getItem(key);
      if (had) { localStorage.removeItem(key); }
      unpaired(had ? 'This device\'s access ended: it was removed on the computer, or not used for 30 days. Pair it again.' : 'This device is not paired.');
    } else if (error && error.code === 'SND-REMOTE-004') {
      lost('Remote access is off on the computer.');
    } else if (error && error.status) {
      lost('The computer answered with an error. Trying again.');
    } else {
      lost('Not connected to the computer. Is the ssh tunnel up?');
    }
  }

  function read() {
    var mine = ++turn;
    pending = mine;
    return get('/app/session').then(function (device) {
      return get('/sindri/boards').then(function (listed) {
        var all = listed.boards || [];
        var id = all.some(function (b) { return b.id === boardId; }) ? boardId : all.length ? all[0].id : null;
        return (id ? get('/sindri/boards/' + encodeURIComponent(id)) : Promise.resolve(null)).then(function (read) {
          if (mine !== turn) { return; }
          boards = all;
          boardId = id;
          shown = read && read.board;
          byId('pair').hidden = true;
          byId('board').hidden = false;
          byId('device').textContent = 'Paired as ' + device.name;
          // why: a redraw takes the focus away, so an answer that says the same leaves the screen alone
          var says = JSON.stringify([boards, boardId, shown]);
          if (says !== drawn) { drawn = says; draw(); }
          live(true);
          banner('');
        });
      });
    }).catch(function (error) { if (mine === turn) { failed(error); } }).finally(function () {
      if (pending === mine) { pending = 0; }
    });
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
      return pill(b.name, b.id === boardId, function () { boardId = b.id; radar = false; lost('Loading…'); read(); });
    });
    byId('boards').replaceChildren.apply(byId('boards'), picks);
    if (!shown) {
      byId('title').textContent = 'Boards';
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
    byId('title').textContent = 'Boards';
    byId('columns').replaceChildren.apply(byId('columns'), pills);
    byId('empty').textContent = !radar && !list.length ? column + ' is empty' : '';
    byId('cards').replaceChildren.apply(byId('cards'), list.map(function (c) {
      var item = el('li');
      var tags = radar ? [[c.column, '']].concat(c.tags) : c.tags;
      item.append.apply(item, [el('b', '', c.title)].concat(tags.map(tag)));
      return item;
    }));
  }

  function watch() {
    clearInterval(timer);
    // A timer tick must not supersede a slower read before its timeout can mark the board stale.
    timer = setInterval(function () {
      if (!pending && document.visibilityState === 'visible' && byId('pair').hidden) { read(); }
    }, every);
  }

  function start() {
    return fetch('/app/ready', { credentials: 'omit', cache: 'no-store', signal: AbortSignal.timeout(8000) }).then(function (answer) {
      if (!answer.ok) { return answer.json().catch(function () { return {}; }).then(function (problem) { banner(problem.title === 'SND-REMOTE-004' ? 'Remote access is off on the computer.' : 'The computer answered with an error.'); }); }
      return answer.json().then(function (ready) {
        if (ready.service !== 'sindri-remote' || !/^[0-9a-f]{32}$/.test(ready.installId)) { banner('This address is not Sindri.'); return null; }
        key = 'sindri.device.' + ready.installId;
        if (!localStorage.getItem(key)) { unpaired('This device is not paired.'); watch(); return null; }
        watch();
        return read();
      });
    }).catch(function () { banner('Not connected to the computer. Is the ssh tunnel up?'); setTimeout(start, every); });
  }

  byId('pair').addEventListener('submit', function (event) {
    event.preventDefault();
    if (!key) { banner('Not connected to the computer. Is the ssh tunnel up?'); return; }
    var form = byId('pair');
    banner('Pairing…');
    fetch('/app/pair', {
      method: 'POST',
      credentials: 'omit',
      cache: 'no-store',
      headers: { 'Content-Type': 'application/json', 'X-Sindri-Remote': '1' },
      body: JSON.stringify({ code: form.elements.code.value, name: form.elements.name.value || null })
    }).then(function (answer) {
      return answer.json().then(function (body) {
        if (answer.ok) { localStorage.setItem(key, body.token); form.reset(); banner(''); return read(); }
        banner(body.detail || 'Pairing failed.');
        byId('code').focus();
        return null;
      });
    }).catch(function () { banner('Not connected to the computer. Is the ssh tunnel up?'); });
  });

  // why: a page that was in the background shows what it read before as old until the next read answers
  document.addEventListener('visibilitychange', function () {
    if (document.visibilityState === 'visible' && byId('pair').hidden) { lost('Connecting…'); read(); }
  });

  start();
}());
