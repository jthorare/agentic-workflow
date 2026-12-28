// Names the part of a page under a point. It only reads: it changes nothing on the page, adds no listener and sends no event, so the page can't notice it.
// The app calls it with the point as fractions of the window (0 to 1) and gets one JSON text back, or "null".
// With an id and a test id as the third value it names the one part that has them, or else the part at the point.
// With a third number it names the part with that number among those in view, for the keyboard. It counts round: after the last comes the first.
// It never reads what a person typed: no field's value, no text of an editable area. The one exception is the caption of a submit, reset or plain button input.
(function (across, down, which) {
  'use strict';
  var LIMIT = 2000;
  var NODES = 400;
  var ACTS = 'a[href],button,input,select,textarea,summary,label,[contenteditable=""],[contenteditable="true"],[role="button"],[role="link"],[role="menuitem"],[role="tab"],[role="checkbox"],[role="radio"],[role="switch"],[role="option"]';
  var STOPS = ACTS.replace(',label', '') + ',h1,h2,h3,h4,h5,h6,img,[data-testid],[data-test-id],[data-test],[data-cy],[data-qa]';
  var MOST = 2000;
  var ITEMS = 'li,tr,[role="listitem"],[role="row"],[role="option"],[role="menuitem"]';
  var TYPED = 'input,select,textarea,[contenteditable=""],[contenteditable="true"]';
  var TEST_IDS = ['data-testid', 'data-test-id', 'data-test', 'data-cy', 'data-qa'];
  var ROLES = { BUTTON: 'button', SELECT: 'combobox', TEXTAREA: 'textbox', LI: 'listitem', IMG: 'img', SUMMARY: 'button', H1: 'heading', H2: 'heading', H3: 'heading', H4: 'heading', H5: 'heading', H6: 'heading' };
  var INPUT_ROLES = { button: 'button', submit: 'button', reset: 'button', image: 'button', checkbox: 'checkbox', radio: 'radio', range: 'slider', number: 'spinbutton' };

  function cut(value) { return typeof value === 'string' ? value.slice(0, LIMIT) : ''; }
  function attr(element, name) { return cut(element.getAttribute(name)); }
  function styleOf(element) { return element.ownerDocument.defaultView.getComputedStyle(element); }
  function holds(box, x, y) { return x >= box.left && x < box.right && y >= box.top && y < box.bottom; }

  function deepest(root, x, y) {
    var hit = root.elementFromPoint(x, y);
    while (hit && hit.shadowRoot) {
      var inner = hit.shadowRoot.elementFromPoint(x, y);
      if (!inner || inner === hit) { break; }
      hit = inner;
    }
    return hit;
  }

  // A disabled button is often styled to let the pointer through, so the point finds what is behind it.
  function disabledAt(hit, x, y) {
    var off = hit.querySelectorAll(':disabled,[aria-disabled="true"]');
    for (var i = off.length - 1; i >= 0; i--) {
      var style = styleOf(off[i]);
      if (style.pointerEvents === 'none' && style.visibility !== 'hidden' && holds(off[i].getBoundingClientRect(), x, y)) { return off[i]; }
    }
    return null;
  }

  function frameDocument(element) {
    try { return element.tagName === 'IFRAME' ? element.contentDocument : null; } catch (e) { return null; }
  }

  function textOf(element) {
    var out = '';
    var seen = 0;
    (function walk(node) {
      for (var child = node.firstChild; child && out.length < LIMIT && seen < NODES; child = child.nextSibling) {
        seen++;
        if (child.nodeType === 3) { out += child.nodeValue; continue; }
        if (child.nodeType !== 1 || /^(SCRIPT|STYLE|NOSCRIPT|TEMPLATE)$/i.test(child.tagName) || child.matches(TYPED)) { continue; }
        var style = styleOf(child);
        if (style.display === 'none' || style.visibility === 'hidden') { continue; }
        // inline parts of one word stay one word, so a secret drawn in two colours is still seen as one
        var apart = style.display.indexOf('inline') === 0 ? '' : ' ';
        out += apart;
        walk(child);
        out += apart;
      }
    })(element);
    return cut(out);
  }

  function labelled(element) {
    var ids = attr(element, 'aria-labelledby').split(/\s+/);
    var out = '';
    for (var i = 0; i < ids.length && i < 5; i++) {
      var other = ids[i] && element.getRootNode().getElementById(ids[i]);
      if (other && !other.matches(TYPED)) { out += ' ' + textOf(other); }
    }
    return cut(out.trim());
  }

  function fieldName(element) {
    var type = element.tagName === 'INPUT' ? element.type : '';
    if (type === 'submit' || type === 'reset' || type === 'button') { return attr(element, 'value') || type; }
    var label = element.labels && element.labels.length ? textOf(element.labels[0]).trim() : '';
    return label || attr(element, 'alt') || attr(element, 'placeholder') || attr(element, 'title') || attr(element, 'name');
  }

  // A part in view, whose middle shows: not one that a list or a window above it hides.
  function stands(element, wide, high) {
    var box = element.getBoundingClientRect();
    var left = Math.max(box.left, 0), right = Math.min(box.right, wide), top = Math.max(box.top, 0), bottom = Math.min(box.bottom, high);
    if (right - left < 1 || bottom - top < 1) { return false; }
    var style = styleOf(element);
    if (style.visibility === 'hidden') { return false; }
    var x = (left + right) / 2, y = (top + bottom) / 2, hit = document.elementFromPoint(x, y);
    return !!hit && (element === hit || element.contains(hit) || disabledAt(hit, x, y) === element);
  }

  function numbered(wide, high) {
    var all = document.querySelectorAll(STOPS), parts = [];
    for (var i = 0; i < all.length && i < MOST; i++) {
      if (stands(all[i], wide, high)) { parts.push(all[i]); }
    }
    return parts.length ? parts[((which % parts.length) + parts.length) % parts.length] : null;
  }

  // The part that was marked, where it stands now. Two parts with one name could be mixed up, so then the point decides.
  function known(wide, high) {
    var all = document.querySelectorAll('[id],[data-testid],[data-test-id],[data-test],[data-cy],[data-qa]'), found = null;
    if (all.length > MOST) { return null; }
    for (var i = 0; i < all.length; i++) {
      if (attr(all[i], 'id') !== which.id || testIdOf(all[i]) !== which.testId) { continue; }
      if (found) { return null; }
      found = all[i];
    }
    return found && stands(found, wide, high) ? found : null;
  }

  // The view of a page that changes without loading, as a number: its address stays on the page.
  function viewOf() {
    var address = window.location.pathname + window.location.hash, sum = 7;
    for (var i = 0; i < address.length && i < LIMIT; i++) { sum = (sum * 31 + address.charCodeAt(i)) % 99991; }
    return sum;
  }

  function nameOf(element) {
    var given = attr(element, 'aria-label').trim() || labelled(element);
    if (given) { return given; }
    if (element.matches(TYPED)) { return fieldName(element); }
    if (element.isContentEditable) { return attr(element, 'title'); }
    var picture = element.querySelector('img[alt],svg title');
    return textOf(element).trim() || attr(element, 'alt') || attr(element, 'title') || (picture ? attr(picture, 'alt') || cut(picture.textContent) : '');
  }

  function roleOf(element) {
    var given = attr(element, 'role').trim().split(/\s+/)[0];
    if (given) { return given; }
    if (element.tagName === 'A') { return element.hasAttribute('href') ? 'link' : ''; }
    if (element.tagName === 'INPUT') { return element.type === 'password' ? '' : INPUT_ROLES[element.type] || 'textbox'; }
    return ROLES[element.tagName] || '';
  }

  function testIdOf(element) {
    for (var i = 0; i < TEST_IDS.length; i++) {
      var value = attr(element, TEST_IDS[i]);
      if (value) { return value; }
    }
    return '';
  }

  function withinOf(element) {
    for (var up = element.parentElement; up; up = up.parentElement) {
      var name = testIdOf(up) || attr(up, 'id');
      if (name) { return name; }
    }
    return '';
  }

  function placeOf(element) {
    var item = element.closest(ITEMS);
    var place = { item: 0, items: 0 };
    for (var other = item && item.parentElement ? item.parentElement.firstElementChild : null; other; other = other.nextElementSibling) {
      if (other.tagName !== item.tagName) { continue; }
      place.items++;
      if (other === item) { place.item = place.items; }
    }
    return place;
  }

  try {
    var wide = window.innerWidth, high = window.innerHeight;
    var x = across * wide, y = down * high, left = 0, top = 0;
    var chosen = typeof which === 'number' ? numbered(wide, high) : which ? known(wide, high) : null;
    if (typeof which === 'number' && !chosen) { return 'null'; }
    var hit = chosen || deepest(document, x, y);
    for (var inside = hit && !chosen && frameDocument(hit), depth = 0; inside && depth < 5; inside = frameDocument(hit), depth++) {
      var frame = hit.getBoundingClientRect();
      left += frame.left + hit.clientLeft;
      top += frame.top + hit.clientTop;
      var next = deepest(inside, x - left, y - top);
      if (!next) { break; }
      hit = next;
    }
    if (!hit) { return 'null'; }

    var part = chosen || disabledAt(hit, x - left, y - top) || hit.closest(ACTS) || hit.closest('svg') || hit;
    var box = part.getBoundingClientRect(), place = placeOf(part);
    return JSON.stringify({
      tag: cut(part.tagName).toLowerCase(),
      type: part.tagName === 'INPUT' ? cut(part.type) : '',
      id: attr(part, 'id'),
      testId: testIdOf(part),
      role: roleOf(part),
      name: nameOf(part),
      within: withinOf(part),
      disabled: part.matches(':disabled') || attr(part, 'aria-disabled') === 'true',
      item: place.item,
      items: place.items,
      path: cut(window.location.pathname),
      left: (box.left + left) / wide, top: (box.top + top) / high, width: box.width / wide, height: box.height / high,
      windowWidth: wide, windowHeight: high, view: viewOf()
    });
  } catch (e) {
    return 'null';
  }
})
