// One session's live terminal on the browser page: the screen the computer sends, and a bar of keys.
// It sends no Enter, no text and no size: Enter can start an agent's turn, which costs money, and the terminal on the computer keeps its own size.
// What the terminal says is drawn as text. Of its escape codes only colours, styles and "move right" do anything.
(function () {
  'use strict';
  var firstPicture = 8000;
  var silence = 20000;   // why: the computer pings every 15 seconds, so a longer silence is a dead connection
  var longestWait = 8000;
  var historyStep = 20;
  var ends = {
    'SND-AGENT-015': 'This session has no terminal to show.',
    'SND-AGENT-016': 'The session or its terminal is gone.',
    4015: 'This session has no terminal to show.',
    4016: 'The session or its terminal is gone.',
    4019: 'The computer has as many terminals open as it takes.'
  };
  var keyNames = [['Esc', 'Escape'], ['Tab', 'Tab'], ['←', 'Left', 'Left'], ['↑', 'Up', 'Up'], ['↓', 'Down', 'Down'], ['→', 'Right', 'Right'], ['Ctrl-C', 'C-c']];
  var palette = ['#3b3d42', '#eb5757', '#2eb75b', '#f2994a', '#6c8cff', '#b87be0', '#3fb8c4', '#d0d6e0', '#8a8f98', '#ff7b7b', '#5bd88a', '#ffc078', '#93abff', '#d3a2f2', '#74dbe5', '#f7f8f8'];
  var fillsText = 'This program fills the screen. Scroll it on the computer.';
  var ink = '#f7f8f8';
  var ground = '#08090a';
  var wide = /[\u1100-\u115f\u2e80-\ua4cf\uac00-\ud7a3\uf900-\ufaff\ufe30-\ufe6f\uff00-\uff60\uffe0-\uffe6\u{1f300}-\u{1faff}\u{20000}-\u{3fffd}]/u;
  var joins = /[\p{M}\u200d]/u;
  // why: control characters and the ones that turn the reading direction around could make a line look like another
  var unseen = /[\u0000-\u001f\u007f-\u009f\u200e\u200f\u202a-\u202e\u2066-\u2069]/;
  // colour codes, any other control sequence, a string sequence (a link or a title), any other escape
  var escapes = /\u001b\[([0-9;:]*)([mC])|\u001b\[[0-?]*[ -/]*[@-~]|\u001b[\]P_^X][\s\S]*?(?:\u0007|\u001b\\|$)|\u001b[ -/]*[\s\S]?/y;

  function colour(index) {
    if (index < 16) { return palette[index]; }
    if (index > 231) { var grey = 8 + (index - 232) * 10; return 'rgb(' + [grey, grey, grey] + ')'; }
    var cube = index - 16;
    return 'rgb(' + [Math.floor(cube / 36), Math.floor(cube / 6) % 6, cube % 6].map(function (level) { return level ? 55 + level * 40 : 0; }) + ')';
  }

  // Reads "5;n" or "2;r;g;b" after 38 or 48. Answers the colour, or null, and where the next code starts.
  function extended(codes, at) {
    if (codes[at] === 5 && at + 1 < codes.length) { return [codes[at + 1] >= 0 && codes[at + 1] < 256 ? colour(codes[at + 1]) : null, at + 2]; }
    if (codes[at] === 2) {
      var from = at + 4 < codes.length && codes[at + 1] < 0 ? at + 2 : at + 1;   // the colon form may leave a slot empty before the red
      if (from + 2 < codes.length) { return ['rgb(' + codes.slice(from, from + 3).map(function (c) { return Math.max(0, Math.min(255, c)); }) + ')', from + 3]; }
    }
    return [null, codes.length];
  }

  function paint(pen, parameters) {
    var codes = parameters.split(/[;:]/).map(function (slot) { return slot === '' ? -1 : parseInt(slot, 10); });
    for (var at = 0; at < codes.length;) {
      var code = Math.max(codes[at++], 0);
      if (code === 38 || code === 48) {
        var read = extended(codes, at);
        if (read[0]) { pen[code === 38 ? 'fg' : 'bg'] = read[0]; }
        at = read[1];
      } else if (code === 0) { Object.assign(pen, { fg: '', bg: '', bold: false, dim: false, italic: false, under: false, inverse: false });
      } else if (code === 1) { pen.bold = true;
      } else if (code === 2) { pen.dim = true;
      } else if (code === 3) { pen.italic = true;
      } else if (code === 4) { pen.under = true;
      } else if (code === 7) { pen.inverse = true;
      } else if (code === 22) { pen.bold = pen.dim = false;
      } else if (code === 23) { pen.italic = false;
      } else if (code === 24) { pen.under = false;
      } else if (code === 27) { pen.inverse = false;
      } else if (code === 39) { pen.fg = '';
      } else if (code === 49) { pen.bg = '';
      } else if (code >= 30 && code <= 37) { pen.fg = palette[code - 30];
      } else if (code >= 40 && code <= 47) { pen.bg = palette[code - 40];
      } else if (code >= 90 && code <= 97) { pen.fg = palette[code - 82];
      } else if (code >= 100 && code <= 107) { pen.bg = palette[code - 92]; }
    }
  }

  // One line as runs of text with the same look. The pen goes on into the next line. `cursor` is the column to mark, or -1.
  function runsOf(line, pen, cursor) {
    var runs = [];
    var column = 0;
    function put(text, look) {
      var last = runs[runs.length - 1];
      if (last && last.look === look) { last.text += text; } else { runs.push({ text: text, look: look }); }
    }
    function cell(text, columns, look) {
      put(text, JSON.stringify(cursor >= column && cursor < column + columns ? Object.assign({}, look, { inverse: !look.inverse }) : look));
      column += columns;
    }
    for (var at = 0; at < line.length && column < 1000;) {
      if (line[at] === '\u001b') {
        escapes.lastIndex = at;
        var found = escapes.exec(line);
        if (found[2] === 'm') { paint(pen, found[1]); }
        if (found[2] === 'C') { for (var n = Math.min(parseInt(found[1], 10) || 1, 1000 - column); n > 0; n--) { cell(' ', 1, {}); } }
        at = escapes.lastIndex;
        continue;
      }
      var letter = String.fromCodePoint(line.codePointAt(at));
      at += letter.length;
      if (unseen.test(letter)) { continue; }
      if (joins.test(letter) && runs.length) { runs[runs.length - 1].text += letter; } else { cell(letter, wide.test(letter) ? 2 : 1, pen); }
    }
    while (cursor >= column) { cell(' ', 1, {}); }
    return runs;
  }

  function spanOf(run) {
    var look = JSON.parse(run.look);
    var span = document.createElement('span');
    span.textContent = run.text;
    var front = look.inverse ? look.bg || ground : look.fg;
    var back = look.inverse ? look.fg || ink : look.bg;
    if (front) { span.style.color = front; }
    if (back) { span.style.backgroundColor = back; }
    if (look.bold) { span.style.fontWeight = 'bold'; }
    if (look.dim) { span.style.opacity = '.6'; }
    if (look.italic) { span.style.fontStyle = 'italic'; }
    if (look.under) { span.style.textDecoration = 'underline'; }
    return span;
  }

  // `page` is what the rest of the page lends: credential() (it asks first which Sindri answers), ask(path, credential, body), and read().
  window.sindriTerminal = function (page) {
    var epoch = 0;
    var target = null;
    var socket = null;
    var isLive = false;
    var readOnly = false;
    var tries = 0;
    var redial = null;
    var waiting = false;   // a dial that waits until someone looks at the page
    var watchdog = null;
    var heardAt = 0;
    var drawn = [];
    var history = { back: 0, hist: 0 };
    var fills = false;   // a program that fills the screen (vim, less) keeps no older lines
    var told = false;
    var scrolledTo = 0;
    var buttons = [];

    function byId(id) { return document.getElementById(id); }
    function looking() { return document.visibilityState === 'visible'; }
    function say(text) { if (byId('status').textContent !== text) { byId('status').textContent = text; } }

    function live(now) {
      isLive = now;
      byId('screen').classList.toggle('stale', !now);
      buttons.forEach(function (b) { b.node.disabled = !now || !b.can(); });
    }

    function send(message) {
      if (socket && socket.readyState === 1) { socket.send(JSON.stringify(message)); }
    }

    // why: only on a live picture that someone looks at. A key pressed while the connection is cut is dropped, never sent later
    function button(text, name, can, press) {
      var node = document.createElement('button');
      node.type = 'button';
      node.textContent = text;
      node.disabled = true;
      if (name) { node.setAttribute('aria-label', name); }
      node.addEventListener('click', function () { if (isLive && looking() && can()) { press(); } });
      buttons.push({ node: node, can: can });
      return node;
    }

    function hangUp() {
      clearTimeout(redial);
      clearTimeout(watchdog);
      waiting = false;
      var old = socket;
      socket = null;
      if (old) { old.onopen = old.onmessage = old.onclose = null; old.close(); }
    }

    function listen(within) {
      clearTimeout(watchdog);
      watchdog = setTimeout(function () { cut(); }, within);
    }

    function draw(frame) {
      var screen = byId('screen');
      var follow = Math.abs((screen.scrollTop || 0) - scrolledTo) < 4;   // until the person scrolls away
      var pen = {};
      frame.rows.forEach(function (line, y) {
        line = String(line);
        var cursor = !frame.back && frame.cursor && frame.cursor.y === y ? frame.cursor.x : -1;
        var is = JSON.stringify([line, pen, cursor]);
        var row = drawn[y];
        if (!row) { row = drawn[y] = { node: document.createElement('div') }; screen.append(row.node); }
        if (row.is !== is) {
          row.node.replaceChildren.apply(row.node, runsOf(line, pen, cursor).map(spanOf));
          row.is = is;
          row.pen = Object.assign({}, pen);
        }
        pen = Object.assign({}, row.pen);
      });
      if (drawn.length > frame.rows.length) {
        drawn.length = frame.rows.length;
        screen.replaceChildren.apply(screen, drawn.map(function (row) { return row.node; }));
      }
      if (follow && frame.cursor && drawn[frame.cursor.y]) {
        var line = drawn[frame.cursor.y].node;
        screen.scrollTop = Math.max(0, line.offsetTop + line.offsetHeight + 8 - screen.clientHeight);
        scrolledTo = screen.scrollTop;
      }
    }

    function heard(message) {
      if (message.t === 'ping') { send({ t: 'pong' }); }
      if (message.t === 'ready') { readOnly = message.readOnly === true; }
      if (message.t !== 'frame' || !Array.isArray(message.rows)) { return; }
      tries = 0;
      history = { back: message.back || 0, hist: message.hist || 0 };
      fills = message.alt === 1;
      told = told && fills;
      draw(message);
      readOnly = readOnly || message.dead === 1;
      live(true);
      say(message.dead ? 'The program in this terminal has ended.' : history.back ? 'You are looking ' + history.back + ' lines back.' : told ? fillsText : '');
    }

    function stop(text) {
      hangUp();
      live(false);
      say(text);
      byId('retry').hidden = false;
    }

    function again() {
      var mine = epoch;
      hangUp();
      live(false);
      say('Not connected. Trying again.');
      redial = setTimeout(function () {
        if (mine !== epoch) { return; }
        if (looking()) { dial(); } else { waiting = true; }
      }, Math.min(longestWait, 1000 * Math.pow(2, tries++)));
    }

    // `since`: leave a socket alone that has said something after that time.
    function cut(since) { if (socket && !(heardAt >= since)) { again(); } }

    // why: a browser says nothing about a refusal before the socket opened, but the same address answers a plain read with the reason
    async function whyRefused(path) {
      var mine = epoch;
      hangUp();
      live(false);
      var code = null;
      try { await page.ask(path, await page.credential()); } catch (error) { code = error && error.code; }
      if (mine !== epoch) { return; }
      if (ends[code]) { stop(ends[code]); } else { again(); }
    }

    async function dial() {
      var mine = epoch;
      var place = '/sindri/sessions/' + target.provider + '/' + target.id + '/terminal';
      var path = '/sindri/sessions/' + encodeURIComponent(target.provider) + '/' + encodeURIComponent(target.id) + '/terminal';
      var ticket;
      waiting = false;
      byId('retry').hidden = true;
      live(false);
      say('Connecting…');
      try {
        ticket = (await page.ask('/app/ticket', await page.credential(), { path: place })).ticket;
      } catch (error) {
        if (mine !== epoch) { return; }
        again();
        // why: the page's own read knows what to do about a refused credential or another computer, and closes this terminal then
        if (error && (error.status === 401 || error.moved)) { page.read(); }
        return;
      }
      if (mine !== epoch) { return; }
      var opened = false;
      var mySocket = socket = new WebSocket((location.protocol === 'https:' ? 'wss://' : 'ws://') + location.host + path, ['sindri', 'sindri.ticket.' + ticket]);
      readOnly = false;
      listen(firstPicture);
      socket.onopen = function () {
        opened = true;
        // The ticket already said who this is; the message only has to carry a token. The size is how much is drawn, it changes no terminal.
        send({ t: 'hello', v: 1, token: 'paired', cols: 200, rows: 200 });
        if (!looking()) { send({ t: 'attention', state: 'hidden' }); }
      };
      socket.onmessage = function (event) {
        var message;
        try { message = JSON.parse(event.data); } catch (error) { return; }
        if (!message) { return; }
        heardAt = Date.now();
        if (isLive || message.t === 'frame') { listen(silence); }
        heard(message);
      };
      socket.onclose = function (event) {
        if (socket !== mySocket) { return; }
        if (ends[event.code]) { stop(ends[event.code]); } else if (opened) { again(); } else { whyRefused(path); }
      };
    }

    function close() {
      epoch++;
      hangUp();
      target = null;
      drawn = [];
      told = false;
      scrolledTo = 0;
      byId('screen').replaceChildren();
      byId('whose').textContent = '';
      byId('status').textContent = '';
      byId('retry').hidden = true;
      byId('terminal').hidden = true;
    }

    function open(session, name) {
      close();
      target = session;
      tries = 0;
      byId('terminal').hidden = false;
      byId('whose').textContent = name;
      dial();
    }

    // why: the next tap counts from here, not from the last picture, so two quick taps go twice as far
    function scroll(back) {
      history.back = back;
      send({ t: 'scroll', back: back });
    }

    function typing() { return !readOnly; }
    byId('keys').append.apply(byId('keys'), keyNames.map(function (key) {
      return button(key[0], key[2], typing, function () { send({ t: 'key', key: key[1] }); });
    }).concat([
      button('Older', 'Older lines', function () { return fills || history.back < history.hist; }, function () {
        if (fills) { told = true; say(fillsText); return; }
        scroll(Math.min(history.hist, history.back + historyStep));
      }),
      button('Newer', 'Newer lines', function () { return history.back > 0; }, function () { scroll(Math.max(0, history.back - historyStep)); })
    ]));
    byId('retry').addEventListener('click', function () { if (target) { tries = 0; dial(); } });

    document.addEventListener('visibilitychange', function () {
      if (!target) { return; }
      send({ t: 'attention', state: looking() ? 'focused' : 'hidden' });
      if (looking() && waiting) { tries = 0; dial(); }
    });

    return { open: open, close: close, cut: cut, isOpen: function () { return target !== null; } };
  };
}());
